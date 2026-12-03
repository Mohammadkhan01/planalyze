import { Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthService } from '../core/auth.service';
import { TPipe } from '../core/t.pipe';
import { Icon } from './icon';

interface Action {
  link: string;
  icon: string;
  title: string;
  hint: string;
  finance?: boolean;
}

const ACTIONS: Action[] = [
  { link: '/routine', icon: 'check', title: 'Daily routine', hint: 'Tick today\'s jobs' },
  { link: '/collect', icon: 'basket', title: 'Collect', hint: 'Eggs, milk or vegetables' },
  { link: '/livestock', icon: 'paw', title: 'Livestock', hint: 'A birth, a death or a sale' },
  { link: '/animals/milk', icon: 'milk', title: 'Milk sheet', hint: 'Litres from each cow' },
  { link: '/stock', icon: 'box', title: 'Stock', hint: 'Use or buy feed and medicine' },
  { link: '/expenses', icon: 'receipt', title: 'Expenses', hint: 'Record something you paid', finance: true },
  { link: '/wages', icon: 'wallet', title: 'Wages', hint: 'Attendance and pay', finance: true },
];

/** The jobs people do every day, one tap away, so nobody has to learn the menu first. */
@Component({
  selector: 'app-quick-actions',
  imports: [RouterLink, TPipe, Icon],
  template: `
    <section aria-labelledby="qa-h">
      <h2 id="qa-h" class="qa-title">{{ 'What would you like to do?' | t }}</h2>
      <div class="tiles">
        @for (a of actions(); track a.link) {
          <a class="tile" [routerLink]="a.link">
            <span class="ico"><app-icon [name]="a.icon" [size]="22" /></span>
            <span class="txt"><strong>{{ a.title | t }}</strong><small>{{ a.hint | t }}</small></span>
          </a>
        }
      </div>
    </section>
  `,
  styles: `
    .qa-title { margin: 0 0 10px; font-size: 16px; }
    .tiles { display: grid; grid-template-columns: repeat(auto-fit, minmax(210px, 1fr)); gap: 10px; }
    .tile { display: flex; align-items: center; gap: 12px; padding: 12px 14px; border-radius: var(--radius); border: 1px solid var(--border); background: var(--surface); color: var(--text); text-decoration: none; min-height: 56px; }
    .tile:hover { border-color: var(--accent); background: var(--accent-soft); }
    .ico { display: grid; place-items: center; width: 40px; height: 40px; border-radius: 10px; background: var(--accent-soft); color: var(--accent); flex: none; }
    .tile:hover .ico { background: var(--surface); }
    .txt { display: grid; gap: 1px; min-width: 0; }
    .txt strong { font-size: 15px; }
    .txt small { color: var(--muted); font-size: 13px; }
    @media (max-width: 600px) { .tiles { grid-template-columns: repeat(2, minmax(0, 1fr)); } .tile { padding: 10px; gap: 10px; } .txt small { display: none; } }
  `,
})
export class QuickActions {
  private readonly auth = inject(AuthService);
  readonly exclude = input<string[]>([]);

  protected readonly actions = computed(() =>
    ACTIONS.filter((a) => (!a.finance || this.auth.canSeeFinance()) && !this.exclude().includes(a.link)),
  );
}
