import { Component, computed, input } from '@angular/core';

const PATHS: Record<string, string> = {
  dashboard: 'M3 3h7v9H3z M14 3h7v5h-7z M14 12h7v9h-7z M3 16h7v5H3z',
  chart: 'M4 20V10 M10 20V4 M16 20v-8 M22 20H2',
  check: 'M9 11l3 3 8-8 M20 12v7a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V7a2 2 0 0 1 2-2h9',
  basket: 'M5 9l1.5 10h11L19 9 M3 9h18 M9 9l3-5 3 5',
  paw: 'M12 12.5c-2.4 0-4.6 2.4-4.6 4.4 0 1.6 1.2 2.4 2.6 2.4.9 0 1.4-.4 2-.4s1.1.4 2 .4c1.4 0 2.6-.8 2.6-2.4 0-2-2.2-4.4-4.6-4.4z M6.2 9.7c.7 0 1.2.8 1.2 1.8s-.5 1.8-1.2 1.8S5 12.5 5 11.5s.5-1.8 1.2-1.8z M9.8 5.7c.7 0 1.2.8 1.2 1.8s-.5 1.8-1.2 1.8-1.2-.8-1.2-1.8.5-1.8 1.2-1.8z M14.2 5.7c.7 0 1.2.8 1.2 1.8s-.5 1.8-1.2 1.8S13 8.5 13 7.5s.5-1.8 1.2-1.8z M17.8 9.7c.7 0 1.2.8 1.2 1.8s-.5 1.8-1.2 1.8-1.2-.8-1.2-1.8.5-1.8 1.2-1.8z',
  box: 'M21 8l-9-5-9 5v8l9 5 9-5z M3 8l9 5 9-5 M12 13v8',
  layers: 'M12 3l9 5-9 5-9-5z M3 13l9 5 9-5',
  receipt: 'M6 3h12v18l-3-2-3 2-3-2-3 2z M9 8h6 M9 12h6',
  people: 'M16 20v-1.5a3.5 3.5 0 0 0-3.5-3.5h-4A3.5 3.5 0 0 0 5 18.5V20 M10.5 11a3.5 3.5 0 1 0 0-7 3.5 3.5 0 0 0 0 7 M19 20v-1.5a3.5 3.5 0 0 0-2.5-3.3 M15.5 4.2a3.5 3.5 0 0 1 0 6.6',
  wallet: 'M3 7h16a2 2 0 0 1 2 2v9a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z M3 7l2-3h12 M16 13.5h2',
  setup: 'M4 6h10 M18 6h2 M4 12h4 M12 12h8 M4 18h12 M20 18h0 M16 4v4 M10 10v4 M18 16v4',
  user: 'M20 21v-1a5 5 0 0 0-5-5H9a5 5 0 0 0-5 5v1 M12 11a4 4 0 1 0 0-8 4 4 0 0 0 0 8',
  plus: 'M12 5v14 M5 12h14',
  help: 'M9.5 9a2.5 2.5 0 1 1 3.5 2.3c-.7.4-1 .9-1 1.7 M12 17h.01',
  done: 'M5 12.5l4.5 4.5L19 7.5',
  trend: 'M3 17l6-6 4 4 8-8 M15 7h6v6',
  bank: 'M3 10l9-6 9 6 M5 10v8 M9.5 10v8 M14.5 10v8 M19 10v8 M3 20h18',
  truck: 'M2 6h11v10H2z M13 10h4l4 3v3h-8 M6.5 18.5h.01 M17.5 18.5h.01',
  tag: 'M3 12V4h8l10 10-8 8z M7.5 8.5h.01',
  calendar: 'M4 6h16v14H4z M4 10h16 M8 3v4 M16 3v4',
  bell: 'M6 9a6 6 0 0 1 12 0c0 6 2 7 2 7H4s2-1 2-7 M10 20a2 2 0 0 0 4 0',
  milk: 'M8 3h8l1 4v13a1 1 0 0 1-1 1H8a1 1 0 0 1-1-1V7z M7 7h10 M7 12h10',
};

/** A small line icon. Decorative: the text next to it carries the meaning. */
@Component({
  selector: 'app-icon',
  template: `<svg viewBox="0 0 24 24" [attr.width]="size()" [attr.height]="size()" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path [attr.d]="path()" /></svg>`,
  styles: `:host { display: inline-flex; flex: none; } svg { display: block; }`,
})
export class Icon {
  readonly name = input.required<keyof typeof PATHS | string>();
  readonly size = input(20);
  protected readonly path = computed(() => PATHS[this.name()] ?? '');
}
