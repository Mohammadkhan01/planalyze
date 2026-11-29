import { Component, computed, inject, input } from '@angular/core';
import { plain, taka } from '../../core/format';
import { I18n } from '../../core/i18n.service';

export interface Slice {
  label: string;
  value: number;
}

const COLORS = ['#1f7a4d', '#e08a1e', '#3b7dd8', '#c2410c', '#7c5cc4', '#0e9aa7', '#b83280', '#7a8794'];
const MAX_SLICES = 7;

@Component({
  selector: 'app-donut-chart',
  template: `
    <div class="wrap">
      <svg viewBox="0 0 42 42" class="donut" role="img" [attr.aria-label]="i18n.t('Spending by category')">
        <circle cx="21" cy="21" r="15.915" fill="none" stroke="var(--surface-2)" stroke-width="6" />
        @for (s of arcs(); track s.label) {
          <circle cx="21" cy="21" r="15.915" fill="none" [attr.stroke]="s.color" stroke-width="6"
                  [attr.stroke-dasharray]="s.dash" [attr.stroke-dashoffset]="s.offset" />
        }
        <text x="21" y="20" text-anchor="middle" class="t-label">{{ i18n.t('Total') }}</text>
        <text x="21" y="25.5" text-anchor="middle" class="t-value">{{ totalLabel() }}</text>
      </svg>
      <ul class="legend">
        @for (s of arcs(); track s.label) {
          <li>
            <span class="dot" [style.background]="s.color"></span>
            <span class="lbl">{{ s.label }}</span>
            <span class="pct">{{ plain(s.percent) }}%</span>
            <span class="amt">{{ taka(s.value) }}</span>
          </li>
        }
      </ul>
    </div>
  `,
  styles: `
    .wrap { display: flex; gap: 22px; align-items: center; flex-wrap: wrap; }
    .donut { width: 170px; height: 170px; flex: none; transform: rotate(-90deg); }
    .donut text { transform: rotate(90deg); transform-origin: 21px 21px; fill: var(--text); }
    .t-label { font-size: 2.6px; fill: var(--muted) !important; }
    .t-value { font-size: 3.4px; font-weight: 700; }
    .legend { list-style: none; margin: 0; padding: 0; display: grid; gap: 7px; flex: 1; min-width: 200px; font-size: 13px; }
    li { display: grid; grid-template-columns: 12px 1fr auto auto; gap: 8px; align-items: center; }
    .dot { width: 12px; height: 12px; border-radius: 3px; }
    .lbl { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .pct { color: var(--muted); font-variant-numeric: tabular-nums; }
    .amt { font-weight: 600; font-variant-numeric: tabular-nums; min-width: 78px; text-align: right; }
  `,
})
export class DonutChart {
  protected readonly i18n = inject(I18n);
  protected readonly taka = taka;
  protected readonly plain = plain;
  readonly slices = input.required<Slice[]>();

  private readonly total = computed(() => this.slices().reduce((s, x) => s + x.value, 0));

  protected readonly totalLabel = computed(() => {
    this.i18n.lang();
    return taka(this.total());
  });

  protected readonly arcs = computed(() => {
    const total = this.total() || 1;
    const sorted = this.slices().filter((s) => s.value > 0).sort((a, b) => b.value - a.value);
    const head = sorted.slice(0, MAX_SLICES);
    const rest = sorted.slice(MAX_SLICES).reduce((s, x) => s + x.value, 0);
    if (rest > 0) head.push({ label: this.i18n.t('Everything else'), value: rest });
    let used = 0;
    return head.map((s, i) => {
      const percent = (s.value / total) * 100;
      const arc = { ...s, percent: Math.round(percent), color: COLORS[i % COLORS.length], dash: `${percent} ${100 - percent}`, offset: -used };
      used += percent;
      return arc;
    });
  });
}
