import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { describeError } from '../../core/api-error';
import { enterpriseByType } from '../../core/enterprises';
import { FarmApi } from '../../core/farm-api.service';
import { FarmContext } from '../../core/farm-context.service';
import { niceDate, plain, taka } from '../../core/format';
import { I18n } from '../../core/i18n.service';
import { BatchPerformance } from '../../core/models';
import { TPipe } from '../../core/t.pipe';
import { HelpTip } from '../../shared/help-tip';

type Show = 'all' | 'running' | 'finished';

/** One measure shown as a tile: a blank value means the records needed for it are missing, not that it is zero. */
interface Measure {
  label: string;
  value: string;
  hint: string;
  tone: '' | 'good' | 'warn' | 'bad';
}

@Component({
  selector: 'app-performance-page',
  imports: [TPipe, HelpTip],
  templateUrl: './performance-page.html',
  styleUrl: './performance-page.scss',
})
export class PerformancePage {
  private readonly api = inject(FarmApi);
  protected readonly farm = inject(FarmContext);
  protected readonly i18n = inject(I18n);

  protected readonly niceDate = niceDate;
  protected readonly plain = plain;
  protected readonly taka = taka;

  protected readonly batches = signal<BatchPerformance[] | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly show = signal<Show>('running');

  protected readonly visible = computed(() => {
    const list = this.batches() ?? [];
    const show = this.show();
    return list.filter((b) => (show === 'all' ? true : show === 'running' ? b.status === 'Active' : b.status === 'Closed'));
  });

  constructor() {
    effect(() => {
      const id = this.farm.selected()?.id;
      untracked(() => this.load(id));
    });
  }

  protected enterpriseLabel(b: BatchPerformance): string {
    return enterpriseByType(b.enterprise).label;
  }

  protected measures(b: BatchPerformance): Measure[] {
    const t = (key: string, values?: Record<string, string | number>) => this.i18n.t(key, values);
    const main = b.outputs.find((o) => o.isMain);
    const list: Measure[] = [
      {
        label: 'Death rate',
        value: `${plain(b.mortalityPercent)}%`,
        hint: t('{deaths} of {started} animals', { deaths: plain(b.deaths), started: plain(b.started) }),
        tone: b.mortalityPercent >= 10 ? 'bad' : b.mortalityPercent >= 5 ? 'warn' : 'good',
      },
      {
        label: 'Feed conversion',
        value: b.feedConversion === null ? '-' : plain(b.feedConversion),
        hint:
          b.feedConversion === null
            ? t('Needs feed used and meat sold or weight gained')
            : t('{feed} kg of feed for every 1 kg', { feed: plain(b.feedConversion) }),
        tone: '',
      },
    ];
    if (main && main.costPerUnit !== null) {
      list.push({
        label: t('Cost per {unit}', { unit: t(main.unit) }),
        value: taka(main.costPerUnit),
        hint: t('{product}, all costs included', { product: main.product }),
        tone: '',
      });
    } else if (b.costPerKg !== null) {
      list.push({ label: 'Cost per kg sold', value: taka(b.costPerKg), hint: t('All costs included'), tone: '' });
    } else {
      list.push({ label: 'Cost per unit', value: '-', hint: t('Needs something sold or collected'), tone: '' });
    }
    list.push({
      label: 'Profit so far',
      value: taka(b.profit),
      hint: t('{revenue} in, {cost} out', { revenue: taka(b.revenue), cost: taka(b.totalCost) }),
      tone: b.profit < 0 ? 'bad' : 'good',
    });
    return list;
  }

  private load(farmId: string | undefined): void {
    this.error.set(null);
    if (!farmId) {
      this.batches.set(null);
      return;
    }
    this.batches.set(null);
    this.api.batchPerformance(farmId).subscribe({
      next: (b) => {
        this.batches.set(b);
        if (!b.some((x) => x.status === 'Active') && b.length > 0) this.show.set('all');
      },
      error: (e) => this.error.set(describeError(e)),
    });
  }
}
