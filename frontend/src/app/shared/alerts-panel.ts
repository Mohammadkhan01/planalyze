import { Component, effect, inject, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { FarmApi } from '../core/farm-api.service';
import { FarmContext } from '../core/farm-context.service';
import { digits, plain, taka } from '../core/format';
import { I18n } from '../core/i18n.service';
import { Alert } from '../core/models';
import { TPipe } from '../core/t.pipe';

/** The few things that need attention today, worded in the reader's language. Hidden when there is nothing to say. */
@Component({
  selector: 'app-alerts-panel',
  imports: [RouterLink, TPipe],
  template: `
    @if (alerts().length > 0) {
      <section class="card panel attention" aria-labelledby="attn-h">
        <h2 id="attn-h">{{ 'Needs attention' | t }}</h2>
        <ul class="attention-list">
          @for (a of alerts(); track $index) {
            <li [class.critical]="a.severity === 'critical'">
              <span class="dot" aria-hidden="true"></span>
              <a [routerLink]="a.link">{{ message(a) }}</a>
            </li>
          }
        </ul>
      </section>
    }
  `,
  styles: `
    .attention { border-left: 4px solid var(--warn); }
    .attention h2 { margin: 0; font-size: 16px; }
    .attention-list { list-style: none; margin: 0; padding: 0; display: grid; gap: 8px; }
    .attention-list li { display: flex; gap: 10px; align-items: baseline; }
    .attention-list a { color: inherit; text-decoration: none; }
    .attention-list a:hover { text-decoration: underline; }
    .dot { width: 8px; height: 8px; border-radius: 99px; background: var(--warn); flex: none; }
    li.critical .dot { background: var(--danger); }
    li.critical a { font-weight: 600; }
  `,
})
export class AlertsPanel {
  private readonly api = inject(FarmApi);
  private readonly farm = inject(FarmContext);
  private readonly i18n = inject(I18n);

  protected readonly alerts = signal<Alert[]>([]);

  constructor() {
    effect(() => {
      const id = this.farm.selected()?.id;
      untracked(() => this.load(id));
    });
  }

  protected message(a: Alert): string {
    const t = (key: string, values: Record<string, string | number>) => this.i18n.t(key, values);
    const subject = a.subject ?? '';
    switch (a.kind) {
      case 'routine-missed':
        return t('"{task}" was due by {time} and is not done yet.', { task: subject, time: digits(a.detail ?? '') });
      case 'stock-low':
        return (a.amount ?? 0) <= 0
          ? t('{item} has run out.', { item: subject })
          : t('{item} is running low: {qty} {unit} left.', { item: subject, qty: plain(a.amount), unit: this.i18n.t(a.detail ?? '') });
      case 'mortality-high':
        return t('{cycle}: {n} died in the last 14 days ({percent}% of the animals).', { cycle: subject, n: plain(a.days), percent: digits(String(a.amount ?? 0)) });
      case 'cycle-overdue':
        return t('{cycle} is {n} days past its expected end date.', { cycle: subject, n: plain(a.days) });
      case 'buyer-due':
        return t('{buyer} owes {amount} and has not paid for {n} days.', { buyer: subject, amount: taka(a.amount), n: plain(a.days) });
      case 'wages-due':
        return t('{name} is owed {amount} in wages.', { name: subject, amount: taka(a.amount) });
      case 'supplier-due':
        return t('You owe {supplier} {amount} and have not paid for {n} days.', { supplier: subject, amount: taka(a.amount), n: plain(a.days) });
      case 'calving-soon':
        return (a.days ?? 0) < 0
          ? t('{animal} is {n} days past its expected calving date.', { animal: subject, n: plain(-(a.days ?? 0)) })
          : t('{animal} is expected to calve in {n} days.', { animal: subject, n: plain(a.days) });
      case 'weigh-due':
        return t('{n} animals have not been weighed for over 30 days.', { n: plain(a.amount) });
    }
  }

  private load(farmId: string | undefined): void {
    if (!farmId) {
      this.alerts.set([]);
      return;
    }
    this.api.alerts(farmId).subscribe({ next: (a) => this.alerts.set(a), error: () => this.alerts.set([]) });
  }
}
