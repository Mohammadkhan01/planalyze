import { Component, ElementRef, computed, effect, inject, input, signal, untracked, viewChild } from '@angular/core';
import { RouterLink } from '@angular/router';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { describeError } from '../../core/api-error';
import { FarmApi } from '../../core/farm-api.service';
import { I18n } from '../../core/i18n.service';
import { FarmContext } from '../../core/farm-context.service';
import { categoryLabel, newId, niceDate, taka, today } from '../../core/format';
import {
  AllocationMethod, Cycle, ENTERPRISES, EnterpriseType, Expense, ExpenseAllocation, ExpenseCategory, ExpenseDraft,
  ExpenseNature, ExpenseScope, METHODS, NATURES, NATURE_HELP, ProductionUnit, SCOPES, SCOPE_HELP,
} from '../../core/models';
import { TPipe } from '../../core/t.pipe';

const LOW_CONFIDENCE = 0.6;

@Component({
  selector: 'app-expenses-page',
  imports: [ReactiveFormsModule, RouterLink, TPipe],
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
  });

  private expenseId = newId();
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
      })
      .subscribe({
        next: () => {
          this.saving.set(false);
          this.notice.set('Expense saved.');
          this.expenseId = newId();
          this.form.patchValue({ amount: null, vendor: '', note: '' });
          this.form.controls.amount.markAsUntouched();
          this.aiText.set('');
          this.dismissDraft();
          this.page.set(1);
          this.loadList();
        },
        error: (e) => {
          this.error.set(describeError(e));
          this.saving.set(false);
        },
      });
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
