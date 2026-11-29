import { Component, ElementRef, computed, effect, inject, input, signal, untracked, viewChild } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { NgClass } from '@angular/common';
import { RouterLink } from '@angular/router';
import { describeError } from '../../core/api-error';
import { AuthService } from '../../core/auth.service';
import { enterpriseBySlug } from '../../core/enterprises';
import { FarmApi } from '../../core/farm-api.service';
import { FarmContext } from '../../core/farm-context.service';
import { categoryLabel, newId, niceDate, plain, statusClass, statusLabel, taka, today } from '../../core/format';
import { Cycle, CycleOutlook, CyclePnl, ProductionUnit } from '../../core/models';
import { TPipe } from '../../core/t.pipe';

@Component({
  selector: 'app-activity-page',
  imports: [ReactiveFormsModule, RouterLink, NgClass, TPipe],
  templateUrl: './activity-page.html',
  styleUrl: './activity-page.scss',
})
export class ActivityPage {
  private readonly api = inject(FarmApi);
  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly auth = inject(AuthService);
  protected readonly farm = inject(FarmContext);

  readonly slug = input.required<string>();

  protected readonly Math = Math;
  protected readonly taka = taka;
  protected readonly plain = plain;
  protected readonly niceDate = niceDate;
  protected readonly label = categoryLabel;
  protected readonly statusLabel = statusLabel;
  protected readonly statusClass = statusClass;

  protected readonly info = computed(() => enterpriseBySlug(this.slug()));
  protected readonly units = signal<ProductionUnit[]>([]);
  protected readonly outlook = signal<Record<string, CycleOutlook>>({});
  protected readonly pnl = signal<Record<string, CyclePnl | 'loading'>>({});
  protected readonly error = signal<string | null>(null);
  protected readonly busy = signal(false);
  protected readonly dialogError = signal<string | null>(null);
  protected readonly target = signal<Cycle | null>(null);

  protected readonly mine = computed(() => this.farm.cycles().filter((c) => c.enterprise === this.info()?.type));
  protected readonly running = computed(() => this.mine().filter((c) => c.status === 'Active'));
  protected readonly past = computed(() => this.mine().filter((c) => c.status === 'Closed'));
  protected readonly freeUnits = computed(() => this.units().filter((u) => !u.isArchived));

  protected readonly totals = computed(() => {
    const rows = this.running().map((c) => this.outlook()[c.id]).filter((r): r is CycleOutlook => !!r);
    const forecast = rows.filter((r) => r.projectedProfit !== null);
    return {
      spent: rows.reduce((s, r) => s + r.costToDate, 0),
      earned: rows.reduce((s, r) => s + r.revenueToDate, 0),
      today: rows.reduce((s, r) => s + r.costToday, 0),
      projected: forecast.length ? forecast.reduce((s, r) => s + (r.projectedProfit ?? 0), 0) : null,
      forecastCount: forecast.length,
      hasRows: rows.length > 0,
    };
  });

  protected readonly startForm = this.fb.group({
    unitId: ['', Validators.required],
    name: ['', [Validators.required, Validators.maxLength(120)]],
    startDate: [today(), Validators.required],
    headCount: [null as number | null, Validators.min(0.001)],
    expectedEndDate: [''],
    expectedRevenue: [null as number | null, Validators.min(0)],
  });
  protected readonly closeForm = this.fb.group({ endDate: [today(), Validators.required] });
  protected readonly forecastForm = this.fb.group({
    expectedEndDate: [''],
    expectedRevenue: [null as number | null, Validators.min(0)],
  });
  protected readonly saleForm = this.fb.group({
    saleDate: [today(), Validators.required],
    product: ['', [Validators.required, Validators.maxLength(80)]],
    quantity: [null as number | null, [Validators.required, Validators.min(0.001)]],
    quantityUnit: ['kg', [Validators.required, Validators.maxLength(20)]],
    rate: [null as number | null, [Validators.required, Validators.min(0)]],
    buyer: [''],
    paidAmount: [0, [Validators.required, Validators.min(0)]],
  });
  private readonly saleTick = signal(0);
  protected readonly saleTotal = computed(() => {
    this.saleTick();
    const { quantity, rate } = this.saleForm.getRawValue();
    return (quantity ?? 0) * (rate ?? 0);
  });
  private saleId = newId();

  private readonly startDialog = viewChild.required<ElementRef<HTMLDialogElement>>('startDialog');
  private readonly closeDialog = viewChild.required<ElementRef<HTMLDialogElement>>('closeDialog');
  private readonly saleDialog = viewChild.required<ElementRef<HTMLDialogElement>>('saleDialog');
  private readonly forecastDialog = viewChild.required<ElementRef<HTMLDialogElement>>('forecastDialog');

  constructor() {
    this.saleForm.valueChanges.subscribe(() => this.saleTick.update((n) => n + 1));
    effect(() => {
      const id = this.farm.selected()?.id;
      untracked(() => {
        this.pnl.set({});
        this.loadSupport(id);
      });
    });
  }

  private loadSupport(farmId: string | undefined): void {
    if (!farmId) {
      this.units.set([]);
      this.outlook.set({});
      return;
    }
    this.api.units(farmId).subscribe({ next: (u) => this.units.set(u), error: (e) => this.error.set(describeError(e)) });
    this.loadOutlook(farmId);
  }

  private loadOutlook(farmId = this.farm.selected()?.id): void {
    if (!farmId || !this.auth.canSeeFinance()) return;
    this.api.dailyOperations(farmId).subscribe({
      next: (ops) => this.outlook.set(Object.fromEntries(ops.cycles.map((c) => [c.cycleId, c]))),
      error: (e) => this.error.set(describeError(e)),
    });
  }

  private refresh(): void {
    this.farm.reloadCycles();
    this.loadOutlook();
  }

  protected row(c: Cycle): CycleOutlook | null {
    return this.outlook()[c.id] ?? null;
  }

  protected progress(r: CycleOutlook): number | null {
    if (r.daysRemaining === null) return null;
    const total = r.daysRunning + r.daysRemaining;
    return total > 0 ? Math.min(100, Math.round((r.daysRunning / total) * 100)) : null;
  }

  protected closeMenu(event: Event): void {
    (event.target as HTMLElement).closest('details')?.removeAttribute('open');
  }

  protected openStart(): void {
    this.dialogError.set(null);
    this.startForm.reset({ unitId: '', name: '', startDate: today(), headCount: null, expectedEndDate: '', expectedRevenue: null });
    this.startDialog().nativeElement.showModal();
  }

  protected confirmStart(): void {
    const type = this.info()?.type;
    if (!type) return;
    if (this.startForm.invalid) {
      this.dialogError.set('Check the highlighted fields, then save.');
      return this.startForm.markAllAsTouched();
    }
    const v = this.startForm.getRawValue();
    this.busy.set(true);
    this.api
      .startCycle({
        unitId: v.unitId,
        enterprise: type,
        name: v.name.trim(),
        startDate: v.startDate,
        headCount: v.headCount || null,
        expectedEndDate: v.expectedEndDate || null,
        expectedRevenue: v.expectedRevenue,
      })
      .subscribe({
        next: () => {
          this.busy.set(false);
          this.startDialog().nativeElement.close();
          this.refresh();
        },
        error: (e) => {
          this.dialogError.set(describeError(e));
          this.busy.set(false);
        },
      });
  }

  protected openClose(cycle: Cycle): void {
    this.target.set(cycle);
    this.dialogError.set(null);
    this.closeForm.reset({ endDate: today() });
    this.closeDialog().nativeElement.showModal();
  }

  protected confirmClose(): void {
    const cycle = this.target();
    if (!cycle || this.closeForm.invalid) return;
    this.busy.set(true);
    this.api.closeCycle(cycle.id, this.closeForm.getRawValue().endDate).subscribe({
      next: () => {
        this.busy.set(false);
        this.closeDialog().nativeElement.close();
        this.refresh();
      },
      error: (e) => {
        this.dialogError.set(describeError(e));
        this.busy.set(false);
      },
    });
  }

  protected openForecast(cycle: Cycle): void {
    this.target.set(cycle);
    this.dialogError.set(null);
    this.forecastForm.reset({ expectedEndDate: cycle.expectedEndDate ?? '', expectedRevenue: cycle.expectedRevenue });
    this.forecastDialog().nativeElement.showModal();
  }

  protected confirmForecast(): void {
    const cycle = this.target();
    if (!cycle || this.forecastForm.invalid) return;
    const { expectedEndDate, expectedRevenue } = this.forecastForm.getRawValue();
    this.busy.set(true);
    this.api.setForecast(cycle.id, expectedEndDate || null, expectedRevenue).subscribe({
      next: () => {
        this.busy.set(false);
        this.forecastDialog().nativeElement.close();
        this.refresh();
      },
      error: (e) => {
        this.dialogError.set(describeError(e));
        this.busy.set(false);
      },
    });
  }

  protected openSale(cycle: Cycle): void {
    this.target.set(cycle);
    this.dialogError.set(null);
    this.saleId = newId();
    this.saleForm.reset({ saleDate: today(), product: '', quantity: null, quantityUnit: 'kg', rate: null, buyer: '', paidAmount: 0 });
    this.saleDialog().nativeElement.showModal();
  }

  protected confirmSale(): void {
    const cycle = this.target();
    if (!cycle) return;
    if (this.saleForm.invalid) return this.saleForm.markAllAsTouched();
    const v = this.saleForm.getRawValue();
    this.busy.set(true);
    this.api
      .createSale({
        id: this.saleId,
        cycleId: cycle.id,
        saleDate: v.saleDate,
        product: v.product.trim(),
        quantity: v.quantity!,
        quantityUnit: v.quantityUnit.trim(),
        rate: v.rate!,
        buyer: v.buyer.trim() || null,
        paidAmount: v.paidAmount,
      })
      .subscribe({
        next: () => {
          this.busy.set(false);
          this.saleDialog().nativeElement.close();
          this.pnl.update((p) => this.without(p, cycle.id));
          this.loadOutlook();
        },
        error: (e) => {
          this.dialogError.set(describeError(e));
          this.busy.set(false);
        },
      });
  }

  protected toggleDetails(cycle: Cycle): void {
    if (this.pnl()[cycle.id]) {
      this.pnl.update((p) => this.without(p, cycle.id));
      return;
    }
    this.pnl.update((p) => ({ ...p, [cycle.id]: 'loading' }));
    this.api.cyclePnl(cycle.id).subscribe({
      next: (r) => this.pnl.update((p) => ({ ...p, [cycle.id]: r })),
      error: (e) => {
        this.error.set(describeError(e));
        this.pnl.update((p) => this.without(p, cycle.id));
      },
    });
  }

  protected report(cycle: Cycle): CyclePnl | null {
    const v = this.pnl()[cycle.id];
    return v && v !== 'loading' ? v : null;
  }

  protected isLoadingDetails(cycle: Cycle): boolean {
    return this.pnl()[cycle.id] === 'loading';
  }

  protected detailsOpen(cycle: Cycle): boolean {
    return !!this.pnl()[cycle.id];
  }

  protected maxBreakdown(r: CyclePnl): number {
    return Math.max(...r.breakdown.map((b) => Math.abs(b.amount)), 1);
  }

  protected invalid(form: { controls: Record<string, { invalid: boolean; touched: boolean }> }, name: string): boolean {
    const c = form.controls[name];
    return c.invalid && c.touched;
  }

  private without<T>(record: Record<string, T>, key: string): Record<string, T> {
    const { [key]: _gone, ...rest } = record;
    return rest;
  }
}
