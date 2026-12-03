import { Component, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { describeError } from '../../core/api-error';
import { FarmApi } from '../../core/farm-api.service';
import { FarmContext } from '../../core/farm-context.service';
import { plain, today } from '../../core/format';
import { I18n } from '../../core/i18n.service';
import { MilkSession, MilkSheetRow } from '../../core/models';
import { TPipe } from '../../core/t.pipe';

@Component({
  selector: 'app-milk-sheet-page',
  imports: [FormsModule, RouterLink, TPipe],
  template: `
    <div class="page-head">
      <div>
        <p><a routerLink="/animals">{{ 'All animals' | t }}</a></p>
        <h1>{{ 'Milk sheet' | t }}</h1>
        <p>{{ 'Enter the litres from each cow for one milking. Leave a cow empty if she was not milked.' | t }}</p>
      </div>
    </div>

    <div class="stack">
      @if (error(); as message) { <div class="alert error" role="alert">{{ message | t }}</div> }
      @if (notice(); as message) { <div class="alert ok" role="status">{{ message }}</div> }

      <section class="card panel">
        <div class="form-grid">
          <div class="field"><label for="ms-date">{{ 'Date' | t }}</label><input id="ms-date" type="date" class="input" [ngModel]="date()" (ngModelChange)="setDate($event)" [max]="today()" /></div>
          <div class="field">
            <label for="ms-session">{{ 'Milking' | t }}</label>
            <select id="ms-session" class="input" [ngModel]="session()" (ngModelChange)="session.set($event)">
              <option value="Morning">{{ 'Morning' | t }}</option>
              <option value="Evening">{{ 'Evening' | t }}</option>
            </select>
          </div>
        </div>
      </section>

      @if (rows() === null) {
        <p class="muted">{{ 'Loading...' | t }}</p>
      } @else if (rows()!.length === 0) {
        <div class="card panel empty">
          <h2>{{ 'No cows to milk yet' | t }}</h2>
          <p>{{ 'Add female cattle that are kept for milk, then come back here.' | t }}</p>
          <a class="btn primary" routerLink="/animals">{{ 'Go to animals' | t }}</a>
        </div>
      } @else {
        <section class="card panel">
          <div class="table-wrap">
            <table class="table">
              <thead><tr><th>{{ 'Cow' | t }}</th><th class="num">{{ 'Litres' | t }}</th><th class="num hide-sm">{{ 'Usual per day' | t }}</th></tr></thead>
              <tbody>
                @for (r of rows(); track r.animalId) {
                  <tr>
                    <td><a [routerLink]="['/animals', r.animalId]"><strong>{{ r.tag }}</strong></a>@if (r.name) { <span class="muted"> {{ r.name }}</span> }</td>
                    <td class="num">
                      <input type="number" inputmode="decimal" step="any" min="0" class="input" style="width: 7rem" [attr.aria-label]="r.tag"
                        [ngModel]="value(r)" (ngModelChange)="setValue(r, $event)" />
                    </td>
                    <td class="num hide-sm">{{ r.averageLastWeek === null ? '-' : plain(r.averageLastWeek) + ' L' }}</td>
                  </tr>
                }
              </tbody>
              <tfoot><tr><th>{{ 'Total' | t }}</th><th class="num">{{ plain(total()) }} L</th><th class="hide-sm"></th></tr></tfoot>
            </table>
          </div>
          <div class="actions">
            <button type="button" class="btn primary" [disabled]="saving()" (click)="save()">{{ 'Save milk' | t }}</button>
          </div>
        </section>
      }
    </div>
  `,
})
export class MilkSheetPage {
  private readonly api = inject(FarmApi);
  private readonly farm = inject(FarmContext);
  private readonly i18n = inject(I18n);

  protected readonly plain = plain;
  protected readonly today = today;
  protected readonly date = signal(today());
  protected readonly session = signal<MilkSession>(new Date().getHours() < 12 ? 'Morning' : 'Evening');
  protected readonly rows = signal<MilkSheetRow[] | null>(null);
  protected readonly entries = signal<Record<string, number | null>>({});
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly notice = signal<string | null>(null);

  constructor() {
    effect(() => {
      const farm = this.farm.selected();
      this.date();
      untracked(() => this.load(farm?.id));
    });
    effect(() => {
      this.session();
      untracked(() => this.fill());
    });
  }

  protected setDate(value: string): void {
    this.date.set(value || today());
  }

  protected value(r: MilkSheetRow): number | null {
    return this.entries()[r.animalId] ?? null;
  }

  protected setValue(r: MilkSheetRow, value: number | string | null): void {
    const n = value === '' || value === null ? null : Number(value);
    this.entries.update((e) => ({ ...e, [r.animalId]: n !== null && Number.isFinite(n) ? n : null }));
  }

  protected total(): number {
    return Object.values(this.entries()).reduce<number>((sum, v) => sum + (v ?? 0), 0);
  }

  protected save(): void {
    const farm = this.farm.selected();
    if (!farm) return;
    this.saving.set(true);
    this.error.set(null);
    const entries = (this.rows() ?? [])
      .map((r) => ({ animalId: r.animalId, litres: this.entries()[r.animalId] ?? null }))
      .filter((e) => e.litres !== null);
    this.api.saveMilkSheet({ farmId: farm.id, date: this.date(), session: this.session(), entries }).subscribe({
      next: (count) => {
        this.saving.set(false);
        this.notice.set(this.i18n.t('Saved milk for {n} cows.', { n: plain(count) }));
        this.load(farm.id);
      },
      error: (e) => {
        this.saving.set(false);
        this.error.set(describeError(e));
      },
    });
  }

  private load(farmId: string | undefined): void {
    if (!farmId) return;
    this.api.milkSheet(farmId, this.date()).subscribe({
      next: (rows) => {
        this.rows.set(rows);
        this.fill();
      },
      error: (e) => this.error.set(describeError(e)),
    });
  }

  private fill(): void {
    const next: Record<string, number | null> = {};
    for (const r of this.rows() ?? []) next[r.animalId] = this.session() === 'Morning' ? r.morning : r.evening;
    this.entries.set(next);
  }
}
