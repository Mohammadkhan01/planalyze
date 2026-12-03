import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { describeError } from '../../core/api-error';
import { ENTERPRISE_GROUPS } from '../../core/enterprises';
import { FarmApi } from '../../core/farm-api.service';
import { FarmContext } from '../../core/farm-context.service';
import { categoryLabel, monthStart, niceDate, taka, today } from '../../core/format';
import { I18n } from '../../core/i18n.service';
import { DailyOperations, FarmPnl } from '../../core/models';
import { buildProjection } from '../../core/projection';
import { DonutChart } from './donut-chart';
import { ProfitBars } from './profit-bars';
import { ProjectionChart } from './projection-chart';
import { AlertsPanel } from '../../shared/alerts-panel';
import { GettingStarted } from '../../shared/getting-started';
import { HelpTip } from '../../shared/help-tip';
import { QuickActions } from '../../shared/quick-actions';
import { TPipe } from '../../core/t.pipe';

@Component({
  selector: 'app-dashboard-page',
  imports: [ReactiveFormsModule, RouterLink, TPipe, ProfitBars, DonutChart, ProjectionChart, AlertsPanel, QuickActions, GettingStarted, HelpTip],
  templateUrl: './dashboard-page.html',
  styleUrl: './dashboard-page.scss',
})
export class DashboardPage {
  private readonly api = inject(FarmApi);
  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly farm = inject(FarmContext);
  private readonly i18n = inject(I18n);

  protected readonly taka = taka;
  protected readonly niceDate = niceDate;
  protected readonly label = categoryLabel;
  protected readonly Math = Math;

  protected readonly range = this.fb.group({ from: [monthStart()], to: [today()] });
  protected readonly report = signal<FarmPnl | null>(null);
  protected readonly ops = signal<DailyOperations | null>(null);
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

  protected readonly profitRows = computed(() =>
    (this.report()?.cycles ?? []).filter((c) => c.revenue !== 0 || c.cost !== 0).map((c) => ({ name: c.name, profit: c.profit })),
  );
  protected readonly categorySlices = computed(() =>
    (this.report()?.costByCategory ?? []).map((b) => ({ label: this.i18n.t(categoryLabel(b.category)), value: b.amount })),
  );
  protected readonly projection = computed(() => {
    const ops = this.ops();
    return ops ? buildProjection(ops) : null;
  });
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
      this.ops.set(null);
      return;
    }
    this.api.dailyOperations(farmId).subscribe({ next: (o) => this.ops.set(o), error: () => this.ops.set(null) });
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
