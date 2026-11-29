import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { describeError } from '../../core/api-error';
import { ENTERPRISE_GROUPS } from '../../core/enterprises';
import { FarmApi } from '../../core/farm-api.service';
import { FarmContext } from '../../core/farm-context.service';
import { categoryLabel, monthStart, niceDate, taka, today } from '../../core/format';
import { FarmPnl } from '../../core/models';
import { TPipe } from '../../core/t.pipe';

@Component({
  selector: 'app-dashboard-page',
  imports: [ReactiveFormsModule, RouterLink, TPipe],
  templateUrl: './dashboard-page.html',
  styleUrl: './dashboard-page.scss',
})
export class DashboardPage {
  private readonly api = inject(FarmApi);
  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly farm = inject(FarmContext);

  protected readonly taka = taka;
  protected readonly niceDate = niceDate;
  protected readonly label = categoryLabel;
  protected readonly Math = Math;

  protected readonly range = this.fb.group({ from: [monthStart()], to: [today()] });
  protected readonly report = signal<FarmPnl | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly activityGroups = computed(() => {
    const rows = this.report()?.cycles ?? [];
    return ENTERPRISE_GROUPS.map((g) => ({
      label: g.label,
      items: g.items
        .map((info) => {
          const mine = rows.filter((r) => r.enterprise === info.type);
          const revenue = mine.reduce((s, r) => s + r.revenue, 0);
          const cost = mine.reduce((s, r) => s + r.cost, 0);
          return { info, count: mine.length, revenue, cost, profit: revenue - cost };
        })
        .filter((i) => i.count > 0),
    })).filter((g) => g.items.length > 0);
  });

  protected readonly maxCategory = computed(() =>
    Math.max(...(this.report()?.costByCategory.map((c) => Math.abs(c.amount)) ?? [0]), 1),
  );
  protected readonly isEmpty = computed(() => {
    const r = this.report();
    return !!r && r.cycles.length === 0 && r.idleOverhead === 0 && r.revenue === 0 && r.excludedSpending === 0;
  });

  constructor() {
    effect(() => {
      const id = this.farm.selected()?.id;
      untracked(() => this.load(id));
    });
  }

  protected reload(): void {
    this.load(this.farm.selected()?.id);
  }

  protected preset(kind: 'month' | 'last' | 'year'): void {
    const now = new Date();
    const iso = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
    if (kind === 'month') this.range.setValue({ from: monthStart(), to: today() });
    if (kind === 'last') {
      this.range.setValue({
        from: iso(new Date(now.getFullYear(), now.getMonth() - 1, 1)),
        to: iso(new Date(now.getFullYear(), now.getMonth(), 0)),
      });
    }
    if (kind === 'year') this.range.setValue({ from: iso(new Date(now.getFullYear(), 0, 1)), to: today() });
    this.reload();
  }

  private load(farmId: string | undefined): void {
    if (!farmId) {
      this.report.set(null);
      return;
    }
    const { from, to } = this.range.getRawValue();
    this.loading.set(true);
    this.error.set(null);
    this.api.farmPnl(farmId, from, to).subscribe({
      next: (r) => {
        this.report.set(r);
        this.loading.set(false);
      },
      error: (e) => {
        this.error.set(describeError(e));
        this.loading.set(false);
      },
    });
  }
}
