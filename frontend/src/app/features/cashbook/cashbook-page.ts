import { Component, ElementRef, computed, effect, inject, signal, untracked, viewChild } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { describeError } from '../../core/api-error';
import { FarmApi } from '../../core/farm-api.service';
import { FarmContext } from '../../core/farm-context.service';
import { newId, niceDate, plain, taka, toIso, today } from '../../core/format';
import { I18n } from '../../core/i18n.service';
import { AccountEntryKind, CashBook, MoneyAccount, MoneyAccountKind } from '../../core/models';
import { OfflineQueue } from '../../core/offline-queue.service';
import { TPipe } from '../../core/t.pipe';
import { HelpTip } from '../../shared/help-tip';

export type Period = '30' | 'month' | '90' | 'custom';

/** The first and last day shown for a period choice. */
export function periodRange(period: Period, now: Date, custom: { from: string; to: string }): { from: string; to: string } {
  const to = toIso(now);
  switch (period) {
    case 'month': return { from: toIso(new Date(now.getFullYear(), now.getMonth(), 1)), to };
    case '90': return { from: toIso(new Date(now.getFullYear(), now.getMonth(), now.getDate() - 89)), to };
    case 'custom': return custom;
    default: return { from: toIso(new Date(now.getFullYear(), now.getMonth(), now.getDate() - 29)), to };
  }
}

export const ENTRY_KINDS: { value: AccountEntryKind; label: string }[] = [
  { value: 'OwnerIn', label: 'Owner put money in' },
  { value: 'OwnerOut', label: 'Owner took money out' },
  { value: 'Transfer', label: 'Moved between my accounts' },
  { value: 'OtherIn', label: 'Other money received' },
  { value: 'OtherOut', label: 'Other money paid' },
];

export const ACCOUNT_KINDS: { value: MoneyAccountKind; label: string }[] = [
  { value: 'Bank', label: 'Bank account' },
  { value: 'MobileBanking', label: 'Mobile banking (bKash, Nagad)' },
  { value: 'Cash', label: 'Cash box' },
];

@Component({
  selector: 'app-cashbook-page',
  imports: [ReactiveFormsModule, TPipe, HelpTip],
  templateUrl: './cashbook-page.html',
  styleUrl: './cashbook-page.scss',
})
export class CashbookPage {
  private readonly api = inject(FarmApi);
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly queue = inject(OfflineQueue);
  protected readonly farm = inject(FarmContext);
  protected readonly i18n = inject(I18n);

  protected readonly taka = taka;
  protected readonly plain = plain;
  protected readonly niceDate = niceDate;
  protected readonly today = today;
  protected readonly entryKinds = ENTRY_KINDS;
  protected readonly accountKinds = ACCOUNT_KINDS;

  protected readonly book = signal<CashBook | null>(null);
  protected readonly accountId = signal<string | null>(null);
  protected readonly period = signal<Period>('30');
  protected readonly custom = signal({ from: toIso(new Date(Date.now() - 29 * 86_400_000)), to: today() });
  protected readonly error = signal<string | null>(null);
  protected readonly formError = signal<string | null>(null);
  protected readonly notice = signal<(() => string) | null>(null);
  protected readonly saving = signal(false);
  protected readonly editing = signal<MoneyAccount | null>(null);
  protected readonly entryKind = signal<AccountEntryKind>('OwnerIn');

  protected readonly total = computed(() => (this.book()?.accounts ?? []).reduce((sum, a) => sum + a.balance, 0));
  protected readonly showAccountColumn = computed(() => this.accountId() === null && (this.book()?.accounts.length ?? 0) > 1);

  private readonly entryDialog = viewChild.required<ElementRef<HTMLDialogElement>>('entryDialog');
  private readonly accountDialog = viewChild.required<ElementRef<HTMLDialogElement>>('accountDialog');
  private entryId = newId();
  private accountNewId = newId();

  protected readonly entryForm = this.fb.group({
    kind: ['OwnerIn' as AccountEntryKind, Validators.required],
    accountId: ['', Validators.required],
    toAccountId: [''],
    amount: [null as number | null, [Validators.required, Validators.min(0.01)]],
    date: [today(), Validators.required],
    note: [''],
  });

  protected readonly accountForm = this.fb.group({
    name: ['', [Validators.required, Validators.maxLength(80)]],
    kind: ['Bank' as MoneyAccountKind, Validators.required],
    openingBalance: [0, Validators.required],
    openingDate: [today(), Validators.required],
  });

  constructor() {
    effect(() => {
      const id = this.farm.selected()?.id;
      this.period();
      this.custom();
      this.accountId();
      untracked(() => this.load(id));
    });
    effect(() => {
      this.queue.sentCount();
      untracked(() => this.load(this.farm.selected()?.id));
    });
    this.entryForm.controls.kind.valueChanges.subscribe((k) => this.entryKind.set(k));
  }

  protected setCustom(field: 'from' | 'to', value: string): void {
    this.custom.update((c) => ({ ...c, [field]: value }));
  }

  protected accountLabel(a: MoneyAccount): string {
    return a.isDefault ? this.i18n.t('Cash in hand') : a.name;
  }

  protected kindLabel(kind: MoneyAccountKind): string {
    return ACCOUNT_KINDS.find((k) => k.value === kind)?.label ?? kind;
  }

  protected openEntry(kind: AccountEntryKind = 'OwnerIn'): void {
    const accounts = this.book()?.accounts ?? [];
    this.entryId = newId();
    this.formError.set(null);
    this.entryKind.set(kind);
    const first = this.accountId() ?? accounts.find((a) => a.isDefault)?.id ?? accounts[0]?.id ?? '';
    this.entryForm.reset({ kind, accountId: first, toAccountId: '', amount: null, date: today(), note: '' });
    this.entryDialog().nativeElement.showModal();
  }

  protected openAccount(account: MoneyAccount | null): void {
    this.editing.set(account);
    this.formError.set(null);
    this.accountNewId = newId();
    this.accountForm.reset(
      account
        ? { name: account.name, kind: account.kind, openingBalance: account.openingBalance, openingDate: account.openingDate }
        : { name: '', kind: 'Bank', openingBalance: 0, openingDate: today() },
    );
    this.accountDialog().nativeElement.showModal();
  }

  protected closeDialogs(): void {
    this.entryDialog().nativeElement.close();
    this.accountDialog().nativeElement.close();
  }

  protected saveEntry(): void {
    const farmId = this.farm.selected()?.id;
    if (!farmId) return;
    if (this.entryForm.invalid) return this.entryForm.markAllAsTouched();
    const v = this.entryForm.getRawValue();
    if (v.kind === 'Transfer' && (!v.toAccountId || v.toAccountId === v.accountId)) {
      this.formError.set('Choose two different accounts to move money between.');
      return;
    }
    this.saving.set(true);
    this.formError.set(null);
    this.api
      .addAccountEntry({
        id: this.entryId, farmId, accountId: v.accountId, toAccountId: v.kind === 'Transfer' ? v.toAccountId : null,
        date: v.date, kind: v.kind, amount: v.amount!, note: v.note.trim() || null,
      })
      .subscribe({
        next: () => {
          this.saving.set(false);
          this.closeDialogs();
          this.notice.set(() => this.i18n.t('Saved: {amount}.', { amount: taka(v.amount!) }));
          this.load(farmId);
        },
        error: (e) => {
          this.formError.set(describeError(e));
          this.saving.set(false);
        },
      });
  }

  protected saveAccount(): void {
    const farmId = this.farm.selected()?.id;
    if (!farmId) return;
    if (this.accountForm.invalid) return this.accountForm.markAllAsTouched();
    const v = this.accountForm.getRawValue();
    const editing = this.editing();
    this.saving.set(true);
    this.formError.set(null);
    const call = editing
      ? this.api.updateAccount(editing.id, { name: v.name.trim(), openingBalance: v.openingBalance, openingDate: v.openingDate })
      : this.api.createAccount({ id: this.accountNewId, farmId, name: v.name.trim(), kind: v.kind, openingBalance: v.openingBalance, openingDate: v.openingDate });
    call.subscribe({
      next: () => {
        this.saving.set(false);
        this.closeDialogs();
        this.load(farmId);
      },
      error: (e) => {
        this.formError.set(describeError(e));
        this.saving.set(false);
      },
    });
  }

  protected closeAccount(account: MoneyAccount): void {
    if (!confirm(this.i18n.t('Close "{name}"? Its history is kept. Its balance must be zero first.', { name: account.name }))) return;
    this.api.retireAccount(account.id).subscribe({
      next: () => {
        if (this.accountId() === account.id) this.accountId.set(null);
        this.load(this.farm.selected()?.id);
      },
      error: (e) => this.error.set(describeError(e)),
    });
  }

  protected deleteLine(entryId: string): void {
    if (!confirm(this.i18n.t('Delete this entry?'))) return;
    this.api.deleteAccountEntry(entryId).subscribe({
      next: () => this.load(this.farm.selected()?.id),
      error: (e) => this.error.set(describeError(e)),
    });
  }

  private load(farmId: string | undefined): void {
    if (!farmId) {
      this.book.set(null);
      return;
    }
    const range = periodRange(this.period(), new Date(), this.custom());
    if (!range.from || !range.to || range.to < range.from) {
      this.error.set('The end date cannot be before the start date.');
      return;
    }
    this.error.set(null);
    this.api.cashBook(farmId, this.accountId(), range.from, range.to).subscribe({
      next: (b) => {
        this.book.set(b);
        if (this.accountId() && !b.accounts.some((a) => a.id === this.accountId())) this.accountId.set(null);
      },
      error: (e) => this.error.set(describeError(e)),
    });
  }
}
