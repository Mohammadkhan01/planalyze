import { Component, DestroyRef, ElementRef, computed, effect, inject, input, signal, untracked, viewChild } from '@angular/core';
import { RouterLink } from '@angular/router';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { forkJoin, of } from 'rxjs';
import { catchError, map } from 'rxjs/operators';
import { describeError } from '../../core/api-error';
import { saveFile } from '../../core/download';
import { FarmApi } from '../../core/farm-api.service';
import { I18n } from '../../core/i18n.service';
import { FarmContext } from '../../core/farm-context.service';
import { categoryLabel, digits, newId, niceDate, taka, today } from '../../core/format';
import {
  AllocationMethod, BillFile, Cycle, ENTERPRISES, EnterpriseType, Expense, ExpenseAllocation, ExpenseCategory, ExpenseDraft,
  ExpenseNature, ExpenseScope, METHODS, MoneyAccount, NATURES, NATURE_HELP, ProductionUnit, SCOPES, SCOPE_HELP,
} from '../../core/models';
import { HelpTip } from '../../shared/help-tip';
import { looksLikeBill } from '../../core/bill-file';
import { ReceiptReader } from '../../core/ocr.service';
import { TPipe } from '../../core/t.pipe';

const LOW_CONFIDENCE = 0.6;
const MAX_BILL_BYTES = 5 * 1024 * 1024;
const MAX_BILLS = 5;
const BILL_TYPES = ['image/jpeg', 'image/png', 'image/webp', 'application/pdf'];

interface PendingBill {
  file: File;
  previewUrl: string | null;
}

const OCR_FIELDS = ['amount', 'date', 'vendor'] as const;

@Component({
  selector: 'app-expenses-page',
  imports: [ReactiveFormsModule, RouterLink, TPipe, HelpTip],
  templateUrl: './expenses-page.html',
  styleUrl: './expenses-page.scss',
})
export class ExpensesPage {
  private readonly api = inject(FarmApi);
  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly farm = inject(FarmContext);
  protected readonly i18n = inject(I18n);

  /** Set from the query string when arriving from a cycle's "Add expense" button. */
  readonly cycleId = input<string>();
  protected readonly forCycle = signal<Cycle | null>(null);

  protected readonly taka = taka;
  protected readonly niceDate = niceDate;
  protected readonly label = categoryLabel;
  protected readonly Math = Math;
  protected readonly enterprises = ENTERPRISES;
  protected readonly scopes = SCOPES;
  protected readonly natures = NATURES;
  protected readonly methods = METHODS;
  protected readonly scopeHelp = SCOPE_HELP;
  protected readonly natureHelp = NATURE_HELP;

  protected readonly categories = signal<ExpenseCategory[]>([]);
  protected readonly units = signal<ProductionUnit[]>([]);
  protected readonly cycles = signal<Cycle[]>([]);
  protected readonly accounts = signal<MoneyAccount[]>([]);
  protected readonly expenses = signal<Expense[]>([]);
  protected readonly total = signal(0);
  protected readonly page = signal(1);
  protected readonly pageSize = 15;
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly notice = signal<string | null>(null);
  protected readonly saving = signal(false);
  protected readonly pages = computed(() => Math.max(1, Math.ceil(this.total() / this.pageSize)));

  protected readonly aiText = signal('');
  protected readonly drafting = signal(false);
  protected readonly draft = signal<ExpenseDraft | null>(null);
  protected readonly draftError = signal<string | null>(null);
  protected readonly lowConfidence = signal<ReadonlySet<string>>(new Set());

  private readonly reader = inject(ReceiptReader);
  protected readonly reading = signal<PendingBill | null>(null);
  protected readonly ocrFields = signal<ReadonlySet<string>>(new Set());
  protected readonly ocrMessage = signal<string | null>(null);

  protected readonly filter = this.fb.group({ category: [''], from: [''], to: [''] });

  protected readonly form = this.fb.group({
    amount: [null as number | null, [Validators.required, Validators.min(0.01)]],
    category: ['Feed', Validators.required],
    nature: ['Operating' as ExpenseNature],
    scope: ['Farm' as ExpenseScope],
    enterprise: ['Fish' as EnterpriseType],
    unitId: [''],
    cycleId: [''],
    method: ['Equal' as AllocationMethod],
    expenseDate: [today(), Validators.required],
    spread: [false],
    coverageStart: [today()],
    coverageEnd: [today()],
    vendor: [''],
    note: [''],
    onCredit: [null as number | null, [Validators.min(0)]],
    accountId: [''],
  });

  private expenseId = newId();

  protected readonly pending = signal<PendingBill[]>([]);
  protected readonly fileError = signal<string | null>(null);
  protected readonly billsTarget = signal<Expense | null>(null);
  protected readonly bills = signal<BillFile[] | 'loading' | null>(null);
  protected readonly billPreviews = signal<Record<string, string>>({});
  protected readonly billError = signal<string | null>(null);
  protected readonly billBusy = signal(false);
  private readonly billsDialog = viewChild.required<ElementRef<HTMLDialogElement>>('billsDialog');
  private readonly formTick = signal(0);
  protected readonly scope = computed(() => (this.formTick(), this.form.controls.scope.value));
  protected readonly spread = computed(() => (this.formTick(), this.form.controls.spread.value));
  protected readonly nature = computed(() => (this.formTick(), this.form.controls.nature.value));
  protected readonly activeUnits = computed(() => this.units().filter((u) => !u.isArchived));
  protected readonly activeCycles = computed(() => this.cycles().filter((c) => c.status === 'Active'));

  private readonly allocDialog = viewChild.required<ElementRef<HTMLDialogElement>>('allocDialog');
  private readonly adjustDialog = viewChild.required<ElementRef<HTMLDialogElement>>('adjustDialog');
  protected readonly allocation = signal<ExpenseAllocation | 'loading' | null>(null);
  protected readonly allocTarget = signal<Expense | null>(null);
  protected readonly adjustTarget = signal<Expense | null>(null);
  protected readonly adjustError = signal<string | null>(null);
  protected readonly adjustForm = this.fb.group({
    delta: [null as number | null, Validators.required],
    note: [''],
  });
  private adjustId = newId();

  constructor() {
    inject(DestroyRef).onDestroy(() => {
      this.pending().forEach((p) => p.previewUrl && URL.revokeObjectURL(p.previewUrl));
      this.revokePreviews();
    });
    this.form.valueChanges.subscribe(() => this.formTick.update((n) => n + 1));
    this.api.categories().subscribe({ next: (c) => this.categories.set(c), error: (e) => this.error.set(describeError(e)) });

    effect(() => {
      const wanted = this.cycleId();
      const cycle = wanted ? this.farm.cycles().find((c) => c.id === wanted && c.status === 'Active') : undefined;
      untracked(() => {
        if (!cycle || this.forCycle()?.id === cycle.id) return;
        this.forCycle.set(cycle);
        this.form.patchValue({ scope: 'Cycle', cycleId: cycle.id, category: 'Feed' });
        if (cycle.farmId !== this.farm.selected()?.id) this.farm.select(cycle.farmId);
      });
    });

    effect(() => {
      const id = this.farm.selected()?.id;
      untracked(() => {
        this.page.set(1);
        this.loadContext(id);
        this.loadList();
      });
    });
  }

  private loadContext(farmId: string | undefined): void {
    if (!farmId) return;
    this.api.units(farmId).subscribe({ next: (u) => this.units.set(u) });
    this.api.cycles(farmId).subscribe({ next: (c) => this.cycles.set(c) });
    this.api.accounts(farmId).subscribe({ next: (a) => this.accounts.set(a) });
  }

  protected loadList(): void {
    const farmId = this.farm.selected()?.id;
    if (!farmId) {
      this.expenses.set([]);
      this.total.set(0);
      return;
    }
    const f = this.filter.getRawValue();
    this.loading.set(true);
    this.api
      .expenses({ farmId, category: f.category, from: f.from, to: f.to, page: this.page(), pageSize: this.pageSize })
      .subscribe({
        next: (r) => {
          this.expenses.set(r.items);
          this.total.set(r.totalCount);
          this.loading.set(false);
        },
        error: (e) => {
          this.error.set(describeError(e));
          this.loading.set(false);
        },
      });
  }

  protected applyFilter(): void {
    this.page.set(1);
    this.loadList();
  }

  protected go(delta: number): void {
    this.page.update((p) => Math.min(this.pages(), Math.max(1, p + delta)));
    this.loadList();
  }

  protected setAiText(event: Event): void {
    this.aiText.set((event.target as HTMLTextAreaElement).value);
  }

  protected makeDraft(): void {
    const text = this.aiText().trim();
    if (text.length < 3) return;
    this.drafting.set(true);
    this.draftError.set(null);
    this.api.draftExpense(text).subscribe({
      next: (d) => {
        this.draft.set(d);
        this.applyDraft(d);
        this.drafting.set(false);
      },
      error: (e) => {
        this.draftError.set(describeError(e, 'The assistant could not read that. Fill the form by hand instead.'));
        this.drafting.set(false);
      },
    });
  }

  private applyDraft(d: ExpenseDraft): void {
    if (d.farmId && d.farmId !== this.farm.selected()?.id && this.farm.farms().some((f) => f.id === d.farmId)) {
      this.farm.select(d.farmId);
    }
    const spread = d.coverageStart !== d.coverageEnd;
    this.form.patchValue({
      amount: d.amount,
      category: this.categories().some((c) => c.key === d.category) ? d.category : 'Other',
      nature: d.nature,
      scope: d.scope,
      enterprise: d.enterprise ?? 'Fish',
      unitId: d.unitId ?? '',
      cycleId: d.cycleId ?? '',
      expenseDate: d.expenseDate,
      spread,
      coverageStart: d.coverageStart,
      coverageEnd: d.coverageEnd,
      vendor: d.vendor ?? '',
      note: d.note ?? '',
    });
    this.expenseId = newId();
    this.lowConfidence.set(
      new Set(Object.entries(d.confidence).filter(([, v]) => v < LOW_CONFIDENCE).map(([k]) => k)),
    );
  }

  protected isLow(field: string): boolean {
    return this.draft() !== null && this.lowConfidence().has(field);
  }

  protected dismissDraft(): void {
    this.draft.set(null);
    this.lowConfidence.set(new Set());
  }

  protected save(): void {
    const farmId = this.farm.selected()?.id;
    if (!farmId) return;
    const v = this.form.getRawValue();
    if (this.form.invalid) return this.form.markAllAsTouched();

    const needsUnit = v.scope === 'Unit' && !v.unitId;
    const needsCycle = v.scope === 'Cycle' && !v.cycleId;
    if (needsUnit || needsCycle) {
      this.error.set(needsUnit ? 'Choose the pond, shed or plot this expense belongs to.' : 'Choose the cycle this expense belongs to.');
      return;
    }

    const unpaid = v.onCredit ?? 0;
    if (unpaid > 0 && !v.vendor.trim()) {
      this.error.set('Write who you bought it from, so we know who you owe.');
      return;
    }
    if (unpaid > (v.amount ?? 0)) {
      this.error.set('The unpaid part cannot be more than the bill.');
      return;
    }

    this.saving.set(true);
    this.error.set(null);
    this.notice.set(null);
    this.api
      .createExpense({
        id: this.expenseId,
        farmId,
        scope: v.scope,
        enterprise: v.scope === 'Enterprise' ? v.enterprise : null,
        unitId: v.scope === 'Unit' ? v.unitId : null,
        cycleId: v.scope === 'Cycle' ? v.cycleId : null,
        category: v.category,
        nature: v.nature,
        method: v.method,
        amount: v.amount!,
        expenseDate: v.expenseDate,
        coverageStart: v.spread ? v.coverageStart : null,
        coverageEnd: v.spread ? v.coverageEnd : null,
        vendor: v.vendor.trim() || null,
        note: v.note.trim() || null,
        onCredit: unpaid > 0 ? unpaid : null,
        accountId: v.accountId || null,
      })
      .subscribe({
        next: (saved) => this.afterSaved(saved),
        error: (e) => {
          this.error.set(describeError(e));
          this.saving.set(false);
        },
      });
  }

  private afterSaved(saved: Expense): void {
    const files = this.pending();
    const finish = (message: string, failed: number) => {
      this.saving.set(false);
      this.notice.set(message);
      if (failed > 0) this.error.set(this.i18n.t('{n} bill file(s) could not be attached. Open the expense and use Bills to try again.', { n: failed }));
      this.expenseId = newId();
      this.form.patchValue({ amount: null, vendor: '', note: '', onCredit: null });
      this.form.controls.amount.markAsUntouched();
      this.aiText.set('');
      this.ocrFields.set(new Set());
      this.ocrMessage.set(null);
      this.clearPending();
      this.dismissDraft();
      this.page.set(1);
      this.loadList();
    };

    if (files.length === 0) return finish('Expense saved.', 0);

    forkJoin(files.map((p) => this.api.uploadBill(saved.id, p.file).pipe(map(() => true), catchError(() => of(false))))).subscribe((results) => {
      const failed = results.filter((ok) => !ok).length;
      finish(failed === 0 ? 'Expense saved with its bill.' : 'Expense saved.', failed);
    });
  }

  protected async pickFiles(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const chosen = Array.from(input.files ?? []);
    input.value = '';
    this.fileError.set(null);
    const current = this.pending();
    const accepted: PendingBill[] = [];
    for (const file of chosen) {
      const problem = this.checkBill(file, current.length + accepted.length) ?? (await this.checkContent(file));
      if (problem) {
        this.fileError.set(problem);
        continue;
      }
      accepted.push({ file, previewUrl: file.type.startsWith('image/') ? URL.createObjectURL(file) : null });
    }
    this.pending.update((now) => [...now, ...accepted]);
  }

  protected exportCsv(): void {
    const farmId = this.farm.selected()?.id;
    if (!farmId) return;
    const f = this.filter.getRawValue();
    this.api.downloadCsv('expenses', { farmId, from: f.from || undefined, to: f.to || undefined }).subscribe({
      next: ({ blob, filename }) => saveFile(blob, filename),
      error: (e) => this.error.set(describeError(e)),
    });
  }

  protected isOcr(field: (typeof OCR_FIELDS)[number]): boolean {
    return this.ocrFields().has(field);
  }

  protected canRead(item: PendingBill): boolean {
    return item.previewUrl !== null && this.reading() === null;
  }

  protected async readBill(item: PendingBill): Promise<void> {
    this.reading.set(item);
    this.ocrMessage.set(null);
    try {
      const found = await this.reader.read(item.file);
      const filled = new Set<string>();
      const form = this.form.controls;
      if (found.amount !== null) { form.amount.setValue(found.amount); filled.add('amount'); }
      if (found.date !== null) { form.expenseDate.setValue(found.date); filled.add('date'); }
      if (found.vendor !== null && !form.vendor.value.trim()) { form.vendor.setValue(found.vendor); filled.add('vendor'); }
      this.ocrFields.set(filled);
      this.ocrMessage.set(
        filled.size === 0
          ? this.i18n.t('Could not read this bill. Please type the amount and date.')
          : this.i18n.t('Filled in from the photo: {fields}. Please check them before saving.', {
              fields: [...filled].map((f) => this.i18n.t({ amount: 'Amount', date: 'Date', vendor: 'Paid to' }[f] ?? f)).join(', '),
            }),
      );
    } catch {
      this.ocrMessage.set(this.i18n.t('Could not read this bill. Please type the amount and date.'));
    } finally {
      this.reading.set(null);
    }
  }

  protected dropPending(item: PendingBill): void {
    if (item.previewUrl) URL.revokeObjectURL(item.previewUrl);
    this.pending.update((list) => list.filter((p) => p !== item));
    this.fileError.set(null);
  }

  private clearPending(): void {
    this.pending().forEach((p) => p.previewUrl && URL.revokeObjectURL(p.previewUrl));
    this.pending.set([]);
    this.fileError.set(null);
  }

  private checkBill(file: File, alreadyHave: number): string | null {
    if (alreadyHave >= MAX_BILLS) return this.i18n.t('You can attach up to {n} files.', { n: MAX_BILLS });
    if (!BILL_TYPES.includes(file.type)) return this.i18n.t('Attach a photo (JPEG, PNG, WebP) or a PDF of the bill.');
    if (file.size > MAX_BILL_BYTES) return this.i18n.t('"{name}" is larger than 5 MB.', { name: file.name });
    return null;
  }

  private async checkContent(file: File): Promise<string | null> {
    return (await looksLikeBill(file)) ? null : this.i18n.t('"{name}" is not a photo or PDF.', { name: file.name });
  }

  protected size(bytes: number): string {
    return bytes >= 1024 * 1024 ? `${digits((bytes / 1024 / 1024).toFixed(1))} MB` : `${digits(String(Math.max(1, Math.round(bytes / 1024))))} KB`;
  }

  protected openBills(expense: Expense): void {
    this.billsTarget.set(expense);
    this.billError.set(null);
    this.bills.set('loading');
    this.billsDialog().nativeElement.showModal();
    this.loadBills(expense.id);
  }

  protected closeBills(): void {
    this.revokePreviews();
    this.billsTarget.set(null);
    this.bills.set(null);
  }

  protected loadedBills(): BillFile[] {
    const b = this.bills();
    return Array.isArray(b) ? b : [];
  }

  private loadBills(expenseId: string): void {
    this.api.billFiles(expenseId).subscribe({
      next: (list) => {
        this.bills.set(list);
        this.syncCount(expenseId, list.length);
        list.filter((f) => f.contentType.startsWith('image/') && !this.billPreviews()[f.id]).forEach((f) =>
          this.api.billBlob(f.id).subscribe({
            next: (blob) => this.billPreviews.update((m) => ({ ...m, [f.id]: URL.createObjectURL(blob) })),
          }),
        );
      },
      error: (e) => {
        this.billsDialog().nativeElement.close();
        this.error.set(describeError(e));
      },
    });
  }

  protected viewBill(file: BillFile): void {
    this.api.billBlob(file.id).subscribe({
      next: (blob) => {
        const url = URL.createObjectURL(blob);
        window.open(url, '_blank', 'noopener');
        setTimeout(() => URL.revokeObjectURL(url), 60_000);
      },
      error: (e) => this.billError.set(describeError(e)),
    });
  }

  protected async addBills(event: Event): Promise<void> {
    const target = this.billsTarget();
    const input = event.target as HTMLInputElement;
    const chosen = Array.from(input.files ?? []);
    input.value = '';
    if (!target || chosen.length === 0) return;
    this.billError.set(null);

    let have = this.loadedBills().length;
    const valid: File[] = [];
    for (const file of chosen) {
      const problem = this.checkBill(file, have + valid.length) ?? (await this.checkContent(file));
      if (problem) this.billError.set(problem);
      else valid.push(file);
    }
    if (valid.length === 0) return;

    this.billBusy.set(true);
    forkJoin(valid.map((f) => this.api.uploadBill(target.id, f).pipe(map(() => null), catchError((e) => of(describeError(e)))))).subscribe((errors) => {
      this.billBusy.set(false);
      const firstError = errors.find((e) => e !== null);
      if (firstError) this.billError.set(firstError);
      this.loadBills(target.id);
    });
  }

  protected removeBill(file: BillFile): void {
    if (!confirm(this.i18n.t('Remove "{name}"?', { name: file.fileName }))) return;
    this.api.deleteBill(file.id).subscribe({
      next: () => this.loadBills(file.expenseId),
      error: (e) => this.billError.set(describeError(e)),
    });
  }

  private syncCount(expenseId: string, count: number): void {
    this.expenses.update((list) => list.map((e) => (e.id === expenseId ? { ...e, attachmentCount: count } : e)));
  }

  private revokePreviews(): void {
    Object.values(this.billPreviews()).forEach((u) => URL.revokeObjectURL(u));
    this.billPreviews.set({});
  }

  protected showSplit(expense: Expense): void {
    this.allocTarget.set(expense);
    this.allocation.set('loading');
    this.allocDialog().nativeElement.showModal();
    this.api.allocation(expense.id).subscribe({
      next: (a) => this.allocation.set(a),
      error: (e) => {
        this.allocDialog().nativeElement.close();
        this.error.set(describeError(e));
      },
    });
  }

  protected loaded(): ExpenseAllocation | null {
    const a = this.allocation();
    return a && a !== 'loading' ? a : null;
  }

  protected openAdjust(expense: Expense): void {
    this.adjustTarget.set(expense);
    this.adjustError.set(null);
    this.adjustId = newId();
    this.adjustForm.reset({ delta: null, note: '' });
    this.adjustDialog().nativeElement.showModal();
  }

  protected confirmAdjust(): void {
    const target = this.adjustTarget();
    const { delta, note } = this.adjustForm.getRawValue();
    if (!target || !delta) return this.adjustForm.markAllAsTouched();
    this.saving.set(true);
    this.api.adjustExpense(target.id, this.adjustId, delta, note.trim() || null).subscribe({
      next: () => {
        this.saving.set(false);
        this.adjustDialog().nativeElement.close();
        this.notice.set('Adjustment recorded. The original entry is unchanged.');
        this.loadList();
      },
      error: (e) => {
        this.adjustError.set(describeError(e));
        this.saving.set(false);
      },
    });
  }

  protected categoryName(key: string): string {
    const match = this.categories().find((c) => c.key === key);
    if (!match) return this.i18n.t(categoryLabel(key));
    return this.i18n.lang() === 'bn' ? match.bangla : match.english;
  }

  protected target(e: Expense): string {
    switch (e.scope) {
      case 'Cycle': return e.cycleName ?? this.i18n.t('Cycle');
      case 'Unit': return e.unitName ?? this.i18n.t('Unit');
      case 'Enterprise': return this.i18n.t('All {name}', { name: this.i18n.t(e.enterprise ?? '') });
      default: return this.i18n.t('Whole farm');
    }
  }

  protected period(e: Expense): string | null {
    return e.coverageStart === e.coverageEnd ? null : this.i18n.t('{from} to {to}', { from: niceDate(e.coverageStart), to: niceDate(e.coverageEnd) });
  }

  protected confidenceLabel(d: ExpenseDraft): string {
    return d.provider === 'heuristic' ? this.i18n.t('Built-in reader') : d.provider;
  }
}
