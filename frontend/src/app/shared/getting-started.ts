import { Component, effect, inject, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { forkJoin } from 'rxjs';
import { FarmApi } from '../core/farm-api.service';
import { FarmContext } from '../core/farm-context.service';
import { plain } from '../core/format';
import { I18n } from '../core/i18n.service';
import { TPipe } from '../core/t.pipe';
import { Icon } from './icon';

interface Step {
  title: string;
  hint: string;
  link: string;
  done: boolean;
}

const HIDDEN_KEY = 'farmops.gettingStarted.hidden';

/** A short checklist for a farm that is not fully set up yet. Disappears once every step is done, or when hidden. */
@Component({
  selector: 'app-getting-started',
  imports: [RouterLink, TPipe, Icon],
  template: `
    @if (steps().length > 0 && !hidden()) {
      <section class="card panel start" aria-labelledby="gs-h">
        <div class="head">
          <div>
            <h2 id="gs-h">{{ 'Get your farm ready' | t }}</h2>
            <p class="muted">{{ i18n.t('{done} of {total} done', { done: plain(doneCount()), total: plain(steps().length) }) }}</p>
          </div>
          <button type="button" class="btn small ghost" (click)="hide()">{{ 'Hide' | t }}</button>
        </div>
        <div class="bar" role="progressbar" [attr.aria-valuenow]="doneCount()" aria-valuemin="0" [attr.aria-valuemax]="steps().length"><span [style.width.%]="(doneCount() / steps().length) * 100"></span></div>
        <ol>
          @for (s of steps(); track s.link + s.title) {
            <li [class.done]="s.done">
              <span class="mark" aria-hidden="true">@if (s.done) { <app-icon name="done" [size]="14" /> }</span>
              <span class="what"><strong>{{ s.title | t }}</strong><small>{{ s.hint | t }}</small></span>
              @if (!s.done) { <a class="btn small" [routerLink]="s.link">{{ 'Open' | t }}</a> }
            </li>
          }
        </ol>
      </section>
    }
  `,
  styles: `
    .start { display: grid; gap: 12px; }
    .head { display: flex; justify-content: space-between; gap: 12px; align-items: start; }
    h2 { margin: 0; font-size: 16px; }
    p { margin: 2px 0 0; }
    .bar { height: 6px; border-radius: 99px; background: var(--surface-2); overflow: hidden; }
    .bar span { display: block; height: 100%; background: var(--accent); }
    ol { list-style: none; margin: 0; padding: 0; display: grid; gap: 8px; }
    li { display: flex; align-items: center; gap: 12px; }
    .mark { display: grid; place-items: center; width: 22px; height: 22px; border-radius: 99px; border: 2px solid var(--border); flex: none; color: #fff; }
    li.done .mark { background: var(--accent); border-color: var(--accent); }
    .what { display: grid; flex: 1; min-width: 0; }
    .what small { color: var(--muted); font-size: 13px; }
    li.done .what { opacity: .65; }
    li.done .what strong { text-decoration: line-through; }
  `,
})
export class GettingStarted {
  private readonly api = inject(FarmApi);
  private readonly farm = inject(FarmContext);
  protected readonly i18n = inject(I18n);
  protected readonly plain = plain;

  protected readonly steps = signal<Step[]>([]);
  protected readonly hidden = signal(localStorage.getItem(HIDDEN_KEY) === '1');

  constructor() {
    effect(() => {
      const id = this.farm.selected()?.id;
      this.farm.cycles();
      untracked(() => this.load(id));
    });
  }

  protected doneCount(): number {
    return this.steps().filter((s) => s.done).length;
  }

  protected hide(): void {
    this.hidden.set(true);
    localStorage.setItem(HIDDEN_KEY, '1');
  }

  private load(farmId: string | undefined): void {
    if (!farmId) {
      this.steps.set([]);
      return;
    }
    forkJoin({ units: this.api.units(farmId), tasks: this.api.routineTasks(farmId), items: this.api.stockItems(farmId) }).subscribe({
      next: ({ units, tasks, items }) => {
        const steps: Step[] = [
          { title: 'Add a pond, shed or plot', hint: 'The places on your farm where animals or crops are kept.', link: '/setup', done: units.length > 0 },
          { title: 'Start a production cycle', hint: 'A batch of animals or a crop season, so costs and sales can be matched to it.', link: '/activity', done: this.farm.cycles().length > 0 },
          { title: 'Set up the daily routine', hint: 'The jobs your workers tick off each day.', link: '/routine', done: tasks.length > 0 },
          { title: 'Add feed and medicine to stock', hint: 'So the app can tell you what is left and when it runs low.', link: '/stock', done: items.length > 0 },
        ];
        this.steps.set(steps.every((s) => s.done) ? [] : steps);
      },
      error: () => this.steps.set([]),
    });
  }
}
