import { Component, computed, inject, input } from '@angular/core';
import { taka } from '../../core/format';
import { I18n } from '../../core/i18n.service';

export interface ProfitRow {
  name: string;
  profit: number;
}

/** Diverging bars around a zero line: profit grows to the right in green, loss to the left in red. */
@Component({
  selector: 'app-profit-bars',
  template: `
    <div class="rows" role="list" [attr.aria-label]="i18n.t('Profit and loss by cycle')">
      @for (r of layout(); track r.name) {
        <div class="row" role="listitem">
          <span class="name" [title]="r.name">{{ r.name }}</span>
          <div class="track" aria-hidden="true">
            <span class="axis" [style.left.%]="axis()"></span>
            <span class="bar" [class.loss]="r.profit < 0" [style.left.%]="r.left" [style.width.%]="r.width"></span>
          </div>
          <span class="val" [class.pos]="r.profit > 0" [class.neg]="r.profit < 0">{{ taka(r.profit) }}</span>
        </div>
      }
    </div>
  `,
  styles: `
    .rows { display: grid; gap: 10px; }
    .row { display: grid; grid-template-columns: 110px 1fr 96px; gap: 10px; align-items: center; font-size: 13px; }
    .name { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .track { position: relative; height: 18px; background: var(--surface-2); border-radius: 6px; }
    .axis { position: absolute; top: -2px; bottom: -2px; width: 2px; background: var(--muted); opacity: .6; }
    .bar { position: absolute; top: 3px; bottom: 3px; border-radius: 4px; background: var(--success); min-width: 2px; }
    .bar.loss { background: var(--danger); }
    .val { font-variant-numeric: tabular-nums; font-weight: 600; text-align: right; white-space: nowrap; }
    @media (max-width: 520px) { .row { grid-template-columns: 84px 1fr 88px; gap: 6px; font-size: 12px; } }
    .pos { color: var(--success); }
    .neg { color: var(--danger); }
  `,
})
export class ProfitBars {
  protected readonly i18n = inject(I18n);
  protected readonly taka = taka;
  readonly rows = input.required<ProfitRow[]>();

  private readonly extent = computed(() => {
    const profits = this.rows().map((r) => r.profit);
    const gain = Math.max(0, ...profits);
    const loss = Math.max(0, ...profits.map((p) => -p));
    return { gain, loss, total: gain + loss || 1 };
  });

  protected readonly axis = computed(() => (this.extent().loss / this.extent().total) * 100);

  protected readonly layout = computed(() => {
    const { total } = this.extent();
    const axis = this.axis();
    return [...this.rows()]
      .sort((a, b) => b.profit - a.profit)
      .map((r) => {
        const width = (Math.abs(r.profit) / total) * 100;
        return { ...r, width, left: r.profit >= 0 ? axis : axis - width };
      });
  });
}
