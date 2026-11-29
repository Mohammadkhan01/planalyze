import { NgClass } from '@angular/common';
import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { describeError } from '../../core/api-error';
import { ENTERPRISE_INFO } from '../../core/enterprises';
import { FarmApi } from '../../core/farm-api.service';
import { I18n } from '../../core/i18n.service';
import { FarmContext } from '../../core/farm-context.service';
import { longDate, niceDate, plain, shortDay, statusClass, statusLabel, taka, today } from '../../core/format';
import { CycleOutlook, DailyOperations } from '../../core/models';
import { TPipe } from '../../core/t.pipe';

@Component({
  selector: 'app-operations-page',
  imports: [ReactiveFormsModule, RouterLink, NgClass, TPipe],
  templateUrl: './operations-page.html',
  styleUrl: './operations-page.scss',
})
export class OperationsPage {
  private readonly api = inject(FarmApi);
  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly farm = inject(FarmContext);
  private readonly i18n = inject(I18n);

  protected readonly Math = Math;
  protected readonly taka = taka;
  protected readonly plain = plain;
  protected readonly niceDate = niceDate;
  protected readonly longDate = longDate;
  protected readonly shortDay = shortDay;
  protected readonly statusLabel = statusLabel;
  protected readonly statusClass = statusClass;
  protected readonly maxDate = today();

  protected readonly dateForm = this.fb.group({ date: [today()] });
  protected readonly ops = signal<DailyOperations | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly isToday = computed(() => this.ops()?.date === today());

  protected readonly groups = computed(() => {
    const rows = this.ops()?.cycles ?? [];
    return ENTERPRISE_INFO.map((info) => ({ info, rows: rows.filter((r) => r.enterprise === info.type) })).filter((g) => g.rows.length > 0);
  });

  protected readonly chartMax = computed(() =>
    Math.max(...(this.ops()?.last14Days.flatMap((p) => [p.cost, p.revenue]) ?? [0]), 1),
  );

  protected readonly summary = computed(() => {
    const ops = this.ops();
    if (!ops) return '';
    const rows = ops.cycles;
    const t = (key: string, params?: Record<string, number | string>) => this.i18n.t(key, params);
    if (rows.length === 0) return t('Nothing was running on this day.');
    const count = (s: string) => rows.filter((r) => r.status === s).length;
    const parts = [
      count('OnTrack') && t('{n} on track', { n: count('OnTrack') }),
      count('Tight') && t('{n} with a thin margin', { n: count('Tight') }),
      count('AtRisk') && t('{n} at risk of a loss', { n: count('AtRisk') }),
      count('NoForecast') && t('{n} without a forecast', { n: count('NoForecast') }),
    ].filter(Boolean);
    const head = rows.length === 1 ? t('{n} cycle running', { n: rows.length }) : t('{n} cycles running', { n: rows.length });
    return `${head}: ${parts.join(', ')}.`;
  });

  protected readonly costVsAverage = computed(() => {
    const ops = this.ops();
    if (!ops || ops.avgDailyCost <= 0) return null;
    return Math.round(((ops.costToday - ops.avgDailyCost) / ops.avgDailyCost) * 100);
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

  protected goToday(): void {
    this.dateForm.setValue({ date: today() });
    this.reload();
  }

  private load(farmId: string | undefined): void {
    if (!farmId) {
      this.ops.set(null);
      return;
    }
    this.loading.set(true);
    this.error.set(null);
    this.api.dailyOperations(farmId, this.dateForm.getRawValue().date).subscribe({
      next: (o) => {
        this.ops.set(o);
        this.loading.set(false);
      },
      error: (e) => {
        this.error.set(describeError(e));
        this.loading.set(false);
      },
    });
  }

  protected progress(r: CycleOutlook): number | null {
    if (r.daysRemaining === null) return null;
    const total = r.daysRunning + r.daysRemaining;
    return total > 0 ? Math.min(100, Math.round((r.daysRunning / total) * 100)) : null;
  }
}
