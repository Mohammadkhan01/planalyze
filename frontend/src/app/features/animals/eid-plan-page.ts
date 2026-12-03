import { Component, effect, inject, signal, untracked } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { describeError } from '../../core/api-error';
import { addDays } from '../../core/animal-format';
import { FarmApi } from '../../core/farm-api.service';
import { FarmContext } from '../../core/farm-context.service';
import { niceDate, plain, taka, today } from '../../core/format';
import { EidPlan, EidPlanRow } from '../../core/models';
import { TPipe } from '../../core/t.pipe';

const FLAGS: Record<EidPlanRow['flag'], { text: string; tone: string }> = {
  'no-weight': { text: 'Weigh it first', tone: 'warn' },
  'needs-gain': { text: 'Needs two weighings', tone: 'warn' },
  'not-gaining': { text: 'Not gaining weight', tone: 'bad' },
  'weigh-again': { text: 'Weigh again', tone: 'warn' },
  'below-wanted': { text: 'Will be under your target weight', tone: 'warn' },
  'on-track': { text: 'On track', tone: 'good' },
};

@Component({
  selector: 'app-eid-plan-page',
  imports: [ReactiveFormsModule, RouterLink, TPipe],
  template: `
    <div class="page-head">
      <div>
        <p><a routerLink="/animals">{{ 'All animals' | t }}</a></p>
        <h1>{{ 'Eid sale planner' | t }}</h1>
        <p>{{ 'See what your fattening cattle and goats should weigh and earn by the sale date, from their weight log.' | t }}</p>
      </div>
    </div>

    <div class="stack">
      @if (error(); as message) { <div class="alert error" role="alert">{{ message | t }}</div> }

      <section class="card panel">
        <form [formGroup]="form" class="stack" (ngSubmit)="reload()" novalidate>
          <div class="form-grid">
          <div class="field"><label for="ep-date">{{ 'Sale date' | t }}</label><input id="ep-date" type="date" class="input" formControlName="targetDate" [min]="today()" /></div>
          <div class="field">
            <label for="ep-price">{{ 'Price per kg (optional)' | t }}</label>
            <input id="ep-price" type="number" inputmode="decimal" min="0" step="any" class="input" formControlName="pricePerKg" />
            <span class="hint">{{ 'Used when you have not entered a price you hope to get for an animal.' | t }}</span>
          </div>
          <div class="field">
            <label for="ep-gain">{{ 'Expected gain per day, kg (optional)' | t }}</label>
            <input id="ep-gain" type="number" inputmode="decimal" min="0" step="any" class="input" formControlName="dailyGainKg" />
            <span class="hint">{{ 'Used for animals that do not have two weighings a week apart yet.' | t }}</span>
          </div>
          <div class="field">
            <label for="ep-want">{{ 'Weight you want to sell at, kg (optional)' | t }}</label>
            <input id="ep-want" type="number" inputmode="decimal" min="0" step="any" class="input" formControlName="wantedKg" />
          </div>
          </div>
          <div class="row"><button type="submit" class="btn primary">{{ 'Update plan' | t }}</button></div>
        </form>
      </section>

      @if (plan(); as p) {
        <div class="stat-row">
          <div class="stat card"><span class="label">{{ 'Days to go' | t }}</span><span class="value">{{ plain(p.daysToTarget) }}</span><span class="hint">{{ niceDate(p.targetDate) }}</span></div>
          <div class="stat card"><span class="label">{{ 'Animals' | t }}</span><span class="value">{{ plain(p.animals) }}</span></div>
          <div class="stat card"><span class="label">{{ 'Expected sales' | t }}</span><span class="value">{{ taka(p.expectedTotal) }}</span></div>
          <div class="stat card"><span class="label">{{ 'Cost so far' | t }}</span><span class="value">{{ taka(p.costTotal) }}</span></div>
          <div class="stat card"><span class="label">{{ 'Expected profit' | t }}</span><span class="value" [class.bad]="p.profitTotal < 0">{{ taka(p.profitTotal) }}</span></div>
        </div>
        @if (p.counted < p.animals) {
          <div class="alert info" role="status">
            {{ 'Totals count only the animals that have both an expected price and a cost.' | t }} {{ plain(p.counted) }} / {{ plain(p.animals) }}.
          </div>
        }
        @if (p.needWeighing > 0) {
          <div class="alert warn" role="status">{{ '{n} animals need a fresh weighing for a good estimate.' | t: { n: plain(p.needWeighing) } }}</div>
        }

        @if (p.rows.length === 0) {
          <div class="card panel empty">
            <h2>{{ 'No fattening animals yet' | t }}</h2>
            <p>{{ 'Add cattle or goats with the purpose "Fattening for sale" and record their weight.' | t }}</p>
            <a class="btn primary" routerLink="/animals">{{ 'Go to animals' | t }}</a>
          </div>
        } @else {
          <section class="card panel">
            <div class="table-wrap">
              <table class="table">
                <thead>
                  <tr>
                    <th>{{ 'Animal' | t }}</th>
                    <th class="num">{{ 'Weight now' | t }}</th>
                    <th class="num hide-sm">{{ 'Gain per day' | t }}</th>
                    <th class="num">{{ 'Weight at sale' | t }}</th>
                    <th class="num">{{ 'Expected price' | t }}</th>
                    <th class="num hide-sm">{{ 'Cost so far' | t }}</th>
                    <th class="num">{{ 'Profit' | t }}</th>
                    <th>{{ 'Status' | t }}</th>
                  </tr>
                </thead>
                <tbody>
                  @for (r of p.rows; track r.animalId) {
                    <tr>
                      <td><a [routerLink]="['/animals', r.animalId]"><strong>{{ r.tag }}</strong></a>@if (r.name) { <span class="muted"> {{ r.name }}</span> }</td>
                      <td class="num">{{ r.latestKg === null ? '-' : plain(r.latestKg) + ' kg' }}@if (r.daysSinceWeighed !== null) { <br /><span class="muted small">{{ plain(r.daysSinceWeighed) }} {{ 'days ago' | t }}</span> }</td>
                      <td class="num hide-sm">{{ r.dailyGainKg === null ? '-' : plain(r.dailyGainKg) }}@if (r.gainAssumed) { <br /><span class="muted small">{{ 'assumed' | t }}</span> }</td>
                      <td class="num">{{ r.projectedKg === null ? '-' : plain(r.projectedKg) + ' kg' }}</td>
                      <td class="num">{{ r.expectedPrice === null ? '-' : taka(r.expectedPrice) }}</td>
                      <td class="num hide-sm">{{ r.costSoFar === null ? '-' : taka(r.costSoFar) }}</td>
                      <td class="num">{{ r.projectedProfit === null ? '-' : taka(r.projectedProfit) }}</td>
                      <td><span class="badge" [class]="'badge ' + flag(r).tone">{{ flag(r).text | t }}</span></td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          </section>
        }
      } @else if (!error()) {
        <p class="muted">{{ 'Loading...' | t }}</p>
      }
    </div>
  `,
})
export class EidPlanPage {
  private readonly api = inject(FarmApi);
  private readonly fb = inject(FormBuilder);
  private readonly farm = inject(FarmContext);

  protected readonly plain = plain;
  protected readonly taka = taka;
  protected readonly niceDate = niceDate;
  protected readonly today = today;
  protected readonly plan = signal<EidPlan | null>(null);
  protected readonly error = signal<string | null>(null);

  protected readonly form = this.fb.group({
    targetDate: [addDays(today(), 60)],
    pricePerKg: [null as number | null],
    dailyGainKg: [null as number | null],
    wantedKg: [null as number | null],
  });

  constructor() {
    effect(() => {
      const farm = this.farm.selected();
      untracked(() => this.reload(farm?.id));
    });
  }

  protected flag(row: EidPlanRow): { text: string; tone: string } {
    return FLAGS[row.flag];
  }

  protected reload(farmId = this.farm.selected()?.id): void {
    if (!farmId) return;
    const v = this.form.getRawValue();
    this.error.set(null);
    this.api.eidPlan(farmId, v.targetDate ?? addDays(today(), 60), v.pricePerKg, v.dailyGainKg, v.wantedKg).subscribe({
      next: (p) => this.plan.set(p),
      error: (e) => this.error.set(describeError(e)),
    });
  }
}
