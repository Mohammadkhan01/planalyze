import { Component, ElementRef, computed, effect, inject, signal, untracked, viewChild } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { describeError } from '../../core/api-error';
import { FarmApi } from '../../core/farm-api.service';
import { FarmContext } from '../../core/farm-context.service';
import { newId, niceDate, plain, taka, today } from '../../core/format';
import { I18n } from '../../core/i18n.service';
import { MoneyAccount, SupplierBalance, SupplierStatement, isQueued } from '../../core/models';
import { OfflineQueue } from '../../core/offline-queue.service';
import { TPipe } from '../../core/t.pipe';
import { HelpTip } from '../../shared/help-tip';

@Component({
  selector: 'app-suppliers-page',
  imports: [ReactiveFormsModule, TPipe, HelpTip],
  templateUrl: './suppliers-page.html',
})
export class SuppliersPage {
  private readonly api = inject(FarmApi);
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly queue = inject(OfflineQueue);
  protected readonly farm = inject(FarmContext);
  protected readonly i18n = inject(I18n);

  protected readonly taka = taka;
  protected readonly plain = plain;
  protected readonly niceDate = niceDate;
  protected readonly today = today;

  protected readonly rows = signal<SupplierBalance[] | null>(null);
  protected readonly accounts = signal<MoneyAccount[]>([]);
  protected readonly statement = signal<SupplierStatement | 'loading' | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly formError = signal<string | null>(null);
  protected readonly notice = signal<(() => string) | null>(null);
  protected readonly saving = signal(false);
  protected readonly owing = computed(() => (this.rows() ?? []).filter((r) => r.due > 0));
  protected readonly totalDue = computed(() => (this.rows() ?? []).reduce((sum, r) => sum + Math.max(0, r.due), 0));
  protected readonly names = computed(() => (this.rows() ?? []).map((r) => r.name));
  protected readonly payingDue = signal<number | null>(null);

  private readonly payDialog = viewChild.required<ElementRef<HTMLDialogElement>>('payDialog');
  private readonly openingDialog = viewChild.required<ElementRef<HTMLDialogElement>>('openingDialog');
  private readonly statementDialog = viewChild.required<ElementRef<HTMLDialogElement>>('statementDialog');
  private payId = newId();
  private openingId = newId();

  protected readonly payForm = this.fb.group({
    supplier: ['', Validators.required],
    amount: [null as number | null, [Validators.required, Validators.min(0.01)]],
    date: [today(), Validators.required],
    accountId: [''],
    note: [''],
  });

  protected readonly openingForm = this.fb.group({
    supplier: ['', Validators.required],
    amount: [null as number | null, [Validators.required, Validators.min(0.01)]],
    date: [today(), Validators.required],
    note: [''],
  });

  constructor() {
    effect(() => {
      const id = this.farm.selected()?.id;
      untracked(() => this.load(id));
    });
    effect(() => {
      this.queue.sentCount();
      untracked(() => this.load(this.farm.selected()?.id));
    });
    this.payForm.controls.supplier.valueChanges.subscribe((name) => {
      const match = (this.rows() ?? []).find((r) => r.name.toLowerCase() === name.trim().toLowerCase());
      this.payingDue.set(match && match.due > 0 ? match.due : null);
    });
  }

  protected openPay(supplier = ''): void {
    this.payId = newId();
    this.formError.set(null);
    const row = (this.rows() ?? []).find((r) => r.name === supplier);
    this.payForm.reset({ supplier, amount: row && row.due > 0 ? row.due : null, date: today(), accountId: '', note: '' });
    this.payingDue.set(row && row.due > 0 ? row.due : null);
    this.payDialog().nativeElement.showModal();
  }

  protected openOpening(): void {
    this.openingId = newId();
    this.formError.set(null);
    this.openingForm.reset({ supplier: '', amount: null, date: today(), note: '' });
    this.openingDialog().nativeElement.showModal();
  }

  protected closeDialogs(): void {
    this.payDialog().nativeElement.close();
    this.openingDialog().nativeElement.close();
  }

  protected savePay(): void {
    const farmId = this.farm.selected()?.id;
    if (!farmId) return;
    if (this.payForm.invalid) return this.payForm.markAllAsTouched();
    const v = this.payForm.getRawValue();
    this.saving.set(true);
    this.formError.set(null);
    this.api
      .paySupplier({
        id: this.payId, farmId, supplier: v.supplier.trim(), date: v.date, amount: v.amount!,
        accountId: v.accountId || null, note: v.note.trim() || null,
      })
      .subscribe({
        next: (result) => {
          this.saving.set(false);
          this.closeDialogs();
          this.notice.set(() =>
            this.i18n.t(isQueued(result) ? 'Saved on this phone: payment of {amount} to {supplier}. It will be sent when you are online.' : 'Payment of {amount} to {supplier} recorded.', {
              amount: taka(v.amount!), supplier: v.supplier.trim(),
            }));
          this.load(farmId);
        },
        error: (e) => {
          this.formError.set(describeError(e));
          this.saving.set(false);
        },
      });
  }

  protected saveOpening(): void {
    const farmId = this.farm.selected()?.id;
    if (!farmId) return;
    if (this.openingForm.invalid) return this.openingForm.markAllAsTouched();
    const v = this.openingForm.getRawValue();
    this.saving.set(true);
    this.formError.set(null);
    this.api
      .addSupplierOpening({ id: this.openingId, farmId, supplier: v.supplier.trim(), date: v.date, amount: v.amount!, note: v.note.trim() || null })
      .subscribe({
        next: () => {
          this.saving.set(false);
          this.closeDialogs();
          this.notice.set(() => this.i18n.t('Added {amount} that you owed {supplier} before using the app.', { amount: taka(v.amount!), supplier: v.supplier.trim() }));
          this.load(farmId);
        },
        error: (e) => {
          this.formError.set(describeError(e));
          this.saving.set(false);
        },
      });
  }

  protected openStatement(row: SupplierBalance): void {
    const farmId = this.farm.selected()?.id;
    if (!farmId) return;
    this.statement.set('loading');
    this.statementDialog().nativeElement.showModal();
    this.api.supplierStatement(farmId, row.name).subscribe({
      next: (s) => this.statement.set(s),
      error: (e) => {
        this.statementDialog().nativeElement.close();
        this.error.set(describeError(e));
      },
    });
  }

  protected loadedStatement(): SupplierStatement | null {
    const s = this.statement();
    return s && s !== 'loading' ? s : null;
  }

  protected print(): void {
    document.body.classList.add('print-dialog');
    window.addEventListener('afterprint', () => document.body.classList.remove('print-dialog'), { once: true });
    window.print();
  }

  private load(farmId: string | undefined): void {
    if (!farmId) {
      this.rows.set(null);
      return;
    }
    this.error.set(null);
    this.api.suppliers(farmId).subscribe({ next: (r) => this.rows.set(r), error: (e) => this.error.set(describeError(e)) });
    this.api.accounts(farmId).subscribe({ next: (a) => this.accounts.set(a) });
  }
}
