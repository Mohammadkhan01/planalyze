import { Component, computed, inject, input } from '@angular/core';
import { compact, niceDate, taka } from '../../core/format';
import { I18n } from '../../core/i18n.service';
import { Projection } from '../../core/projection';

function niceStep(raw: number): number {
  const pow = 10 ** Math.floor(Math.log10(raw));
  const f = raw / pow;
  return (f <= 1 ? 1 : f <= 2 ? 2 : f <= 5 ? 5 : 10) * pow;
}

const W = 640;
const H = 240;
const PAD = { left: 58, right: 14, top: 14, bottom: 30 };

@Component({
  selector: 'app-projection-chart',
  template: `
    <svg [attr.viewBox]="'0 0 ' + w + ' ' + h" class="chart" role="img" [attr.aria-label]="summary()">
      @for (t of yTicks(); track t.value) {
        <line [attr.x1]="pad.left" [attr.x2]="w - pad.right" [attr.y1]="t.y" [attr.y2]="t.y" class="grid" [class.zero]="t.value === 0" />
        <text [attr.x]="pad.left - 8" [attr.y]="t.y + 4" text-anchor="end" class="tick">{{ t.label }}</text>
      }
      @if (shape(); as s) {
        <path [attr.d]="s.past" class="past" />
        <path [attr.d]="s.future" class="future" />
        <line [attr.x1]="s.todayX" [attr.x2]="s.todayX" [attr.y1]="pad.top" [attr.y2]="h - pad.bottom" class="today" />
        <circle [attr.cx]="s.todayX" [attr.cy]="s.todayY" r="4" class="dot" />
        @if (s.profitX !== null) {
          <circle [attr.cx]="s.profitX" [attr.cy]="s.zeroY" r="5" class="goal" />
        }
        @for (x of xTicks(); track x.x) {
          <text [attr.x]="x.x" [attr.y]="h - 8" [attr.text-anchor]="x.anchor" class="tick">{{ x.label }}</text>
        }
      }
    </svg>
    <div class="legend">
      <span><i class="sw past"></i>{{ i18n.t('Last 14 days') }}</span>
      <span><i class="sw future"></i>{{ i18n.t('Projection') }}</span>
      <span><i class="sw goal"></i>{{ i18n.t('Reaches profit') }}</span>
    </div>
  `,
  styles: `
    .chart { width: 100%; height: auto; display: block; }
    .grid { stroke: var(--border); stroke-width: 1; }
    .grid.zero { stroke: var(--muted); stroke-width: 1.5; }
    .tick { font-size: 11px; fill: var(--muted); font-variant-numeric: tabular-nums; }
    .past { fill: none; stroke: var(--accent); stroke-width: 2.5; stroke-linejoin: round; }
    .future { fill: none; stroke: var(--accent); stroke-width: 2.5; stroke-dasharray: 6 5; stroke-linejoin: round; opacity: .85; }
    .today { stroke: var(--muted); stroke-dasharray: 2 4; }
    .dot { fill: var(--accent); stroke: var(--surface); stroke-width: 2; }
    .goal { fill: var(--surface); stroke: var(--success); stroke-width: 3; }
    .legend { display: flex; gap: 16px; flex-wrap: wrap; font-size: 12px; color: var(--muted); margin-top: 6px; }
    .sw { display: inline-block; width: 18px; height: 0; border-top: 3px solid var(--accent); margin-right: 6px; vertical-align: middle; }
    .sw.future { border-top-style: dashed; }
    .sw.goal { width: 10px; height: 10px; border: 3px solid var(--success); border-radius: 50%; }
  `,
})
export class ProjectionChart {
  protected readonly i18n = inject(I18n);
  protected readonly w = W;
  protected readonly h = H;
  protected readonly pad = PAD;
  readonly projection = input.required<Projection>();

  private readonly scale = computed(() => {
    const values = this.projection().points.map((p) => p.value);
    const lo = Math.min(0, ...values);
    const hi = Math.max(0, ...values);
    const step = niceStep((hi - lo || 1) / 3);
    const ticks: number[] = [];
    for (let v = Math.floor(lo / step) * step; v <= Math.ceil(hi / step) * step + step / 2; v += step) ticks.push(Math.round(v));
    return { lo: ticks[0], hi: ticks[ticks.length - 1], ticks };
  });
  private readonly bounds = computed(() => this.scale());

  private y(value: number): number {
    const { lo, hi } = this.bounds();
    return PAD.top + ((hi - value) / (hi - lo)) * (H - PAD.top - PAD.bottom);
  }

  private x(index: number): number {
    const last = Math.max(1, this.projection().points.length - 1);
    return PAD.left + (index / last) * (W - PAD.left - PAD.right);
  }

  protected readonly shape = computed(() => {
    const p = this.projection();
    if (p.points.length < 2) return null;
    const line = (from: number, to: number) =>
      p.points.slice(from, to + 1).map((pt, i) => `${i === 0 ? 'M' : 'L'}${this.x(from + i).toFixed(1)},${this.y(pt.value).toFixed(1)}`).join(' ');
    const profitIndex = p.daysToProfit === null ? null : p.todayIndex + p.daysToProfit;
    return {
      past: line(0, p.todayIndex),
      future: line(p.todayIndex, p.points.length - 1),
      todayX: this.x(p.todayIndex),
      todayY: this.y(p.todayValue),
      zeroY: this.y(0),
      profitX: profitIndex === null ? null : this.x(profitIndex),
    };
  });

  protected readonly yTicks = computed(() => {
    this.i18n.lang();
    return [...this.scale().ticks].reverse().map((value) => ({ value, y: this.y(value), label: compact(value) }));
  });

  protected readonly xTicks = computed(() => {
    const pts = this.projection().points;
    if (pts.length < 2) return [];
    const t = this.projection().todayIndex;
    const idx: { i: number; anchor: string }[] = [{ i: 0, anchor: 'start' }, { i: t, anchor: 'middle' }];
    if (pts.length - 1 > t) idx.push({ i: pts.length - 1, anchor: 'end' });
    const placed: number[] = [];
    return [idx[1], ...idx.slice(2), idx[0]]
      .filter(({ i }) => {
        const x = this.x(i);
        if (placed.some((p) => Math.abs(p - x) < 96)) return false;
        placed.push(x);
        return true;
      })
      .map(({ i, anchor }) => ({ x: this.x(i), anchor, label: i === t ? this.i18n.t('Today') : niceDate(pts[i].date) }));
  });

  protected readonly summary = computed(() => {
    const p = this.projection();
    return this.i18n.t('Running profit is {now} today and projected to be {end} at the end of the forecast.', {
      now: taka(p.todayValue),
      end: taka(p.endValue),
    });
  });
}
