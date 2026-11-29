import { Component, ElementRef, computed, effect, inject, signal, untracked, viewChild } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { describeError } from '../../core/api-error';
import { AuthService } from '../../core/auth.service';
import { FarmApi } from '../../core/farm-api.service';
import { FarmContext } from '../../core/farm-context.service';
import { categoryLabel, newId, niceDate, plain, taka, today } from '../../core/format';
import { Cycle, CyclePnl, ENTERPRISES, EnterpriseType, ProductionUnit } from '../../core/models';

@Component({
  selector: 'app-cycles-page',
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './cycles-page.html',
  styleUrl: './cycles-page.scss',
})
export class CyclesPage {
  private readonly api = inject(FarmApi);
  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly auth = inject(AuthService);
  protected readonly farm = inject(FarmContext);

  protected readonly Math = Math;
  protected readonly taka = taka;
  protected readonly plain = plain;
  protected readonly niceDate = niceDate;
  protected readonly label = categoryLabel;
  protected readonly enterprises = ENTERPRISES;

  protected readonly cycles = signal<Cycle[]>([]);
  protected readonly units = signal<ProductionUnit[]>([]);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly busy = signal(false);
  protected readonly showClosed = signal(false);
  protected readonly pnl = signal<Record<string, CyclePnl | 'loading'>>({});

  protected readonly activeUnits = computed(() => this.units().filter((u) => !u.isArchived));
  protected readonly visible = computed(() =>
    this.cycles().filter((c) => this.showClosed() || c.status === 'Active'),
  );

  protected readonly startForm = this.fb.group({
    unitId: ['', Validators.required],
    enterprise: ['Fish' as EnterpriseType],
    name: ['', [Validators.required, Validators.maxLength(120)]],
    startDate: [today(), Validators.required],
    headCount: [null as number | null, Validators.min(0.001)],
  });

  protected readonly closeForm = this.fb.group({ endDate: [today(), Validators.required] });
  protected readonly saleForm = this.fb.group({
    saleDate: [today(), Validators.required],
    product: ['', [Validators.required, Validators.maxLength(80)]],
    quantity: [null as number | null, [Validators.required, Validators.min(0.001)]],
    quantityUnit: ['kg', [Validators.required, Validators.maxLength(20)]],
    rate: [null as number | null, [Validators.required, Validators.min(0)]],
    buyer: [''],
    paidAmount: [0, [Validators.required, Validators.min(0)]],
  });

  private readonly closeDialog = viewChild.required<ElementRef<HTMLDialogElement>>('closeDialog');
  private readonly saleDialog = viewChild.required<ElementRef<HTMLDialogElement>>('saleDialog');
  protected readonly target = signal<Cycle | null>(null);
  protected readonly dialogError = signal<string | null>(null);
  private saleId = newId();

  protected readonly saleTotal = computed(() => {
    this.saleTick();
    const { quantity, rate } = this.saleForm.getRawValue();
    return (quantity ?? 0) * (rate ?? 0);
  });
  private readonly saleTick = signal(0);

  constructor() {
    this.saleForm.valueChanges.subscribe(() => this.saleTick.update((n) => n + 1));
    effect(() => {
      const id = this.farm.selected()?.id;
      untracked(() => this.load(id));
    });
  }

  private load(farmId: string | undefined): void {
    if (!farmId) {
      this.cycles.set([]);
      this.units.set([]);
      return;
    }
    this.loading.set(true);
    this.error.set(null);
    this.pnl.set({});
    this.api.cycles(farmId).subscribe({
      next: (c) => {
        this.cycles.set(c);
        this.loading.set(false);
      },
      error: (e) => {
        this.error.set(describeError(e));
        this.loading.set(false);
      },
    });
    this.api.units(farmId).subscribe({ next: (u) => this.units.set(u), error: (e) => this.error.set(describeError(e)) });
  }

  protected refresh(): void {
    this.load(this.farm.selected()?.id);
  }

  protected start(): void {
    if (this.startForm.invalid) return this.startForm.markAllAsTouched();
    const v = this.startForm.getRawValue();
    this.run(
      this.api.startCycle({ ...v, name: v.name.trim(), headCount: v.headCount || null }),
      (created) => {
        this.cycles.update((c) => [created, ...c]);
        this.startForm.patchValue({ name: '', headCount: null });
        this.startForm.controls.name.markAsUntouched();
      },
    );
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
      next: (closed) => {
        this.cycles.update((all) => all.map((c) => (c.id === closed.id ? closed : c)));
        this.pnl.update((p) => {
          const { [closed.id]: _gone, ...rest } = p;
          return rest;
        });
        this.busy.set(false);
        this.closeDialog().nativeElement.close();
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
          this.pnl.update((p) => {
            const { [cycle.id]: _gone, ...rest } = p;
            return rest;
          });
          this.togglePnl(cycle, true);
        },
        error: (e) => {
          this.dialogError.set(describeError(e));
          this.busy.set(false);
        },
      });
  }

  protected togglePnl(cycle: Cycle, forceOpen = false): void {
    const current = this.pnl()[cycle.id];
    if (current && !forceOpen) {
      this.pnl.update((p) => {
        const { [cycle.id]: _gone, ...rest } = p;
        return rest;
      });
      return;
    }
    this.pnl.update((p) => ({ ...p, [cycle.id]: 'loading' }));
    this.api.cyclePnl(cycle.id).subscribe({
      next: (r) => this.pnl.update((p) => ({ ...p, [cycle.id]: r })),
      error: (e) => {
        this.error.set(describeError(e));
        this.pnl.update((p) => {
          const { [cycle.id]: _gone, ...rest } = p;
          return rest;
        });
      },
    });
  }

  protected report(cycle: Cycle): CyclePnl | null {
    const value = this.pnl()[cycle.id];
    return value && value !== 'loading' ? value : null;
  }

  protected isLoadingPnl(cycle: Cycle): boolean {
    return this.pnl()[cycle.id] === 'loading';
  }

  protected maxBreakdown(r: CyclePnl): number {
    return Math.max(...r.breakdown.map((b) => Math.abs(b.amount)), 1);
  }

  protected invalid(form: { controls: Record<string, { invalid: boolean; touched: boolean }> }, name: string): boolean {
    const c = form.controls[name];
    return c.invalid && c.touched;
  }

  private run<T>(request: Observable<T>, done: (value: T) => void): void {
    this.busy.set(true);
    this.error.set(null);
    request.subscribe({
      next: (value) => {
        done(value);
        this.busy.set(false);
      },
      error: (e: unknown) => {
        this.error.set(describeError(e));
        this.busy.set(false);
      },
    });
  }
}
