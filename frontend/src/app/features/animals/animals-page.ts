import { Component, computed, effect, inject, signal, untracked, viewChild } from '@angular/core';
import { RouterLink } from '@angular/router';
import { describeError } from '../../core/api-error';
import { ageParts } from '../../core/animal-format';
import { AuthService } from '../../core/auth.service';
import { FarmApi } from '../../core/farm-api.service';
import { FarmContext } from '../../core/farm-context.service';
import { niceDate, plain } from '../../core/format';
import { I18n } from '../../core/i18n.service';
import { AnimalListItem, AnimalPurpose, AnimalStatus } from '../../core/models';
import { TPipe } from '../../core/t.pipe';
import { AnimalFormDialog } from './animal-form-dialog';

type StatusFilter = AnimalStatus | 'All';

@Component({
  selector: 'app-animals-page',
  imports: [RouterLink, TPipe, AnimalFormDialog],
  templateUrl: './animals-page.html',
})
export class AnimalsPage {
  private readonly api = inject(FarmApi);
  protected readonly farm = inject(FarmContext);
  protected readonly auth = inject(AuthService);
  protected readonly i18n = inject(I18n);

  protected readonly plain = plain;
  protected readonly niceDate = niceDate;

  protected readonly animals = signal<AnimalListItem[] | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly notice = signal<string | null>(null);
  protected readonly status = signal<StatusFilter>('Active');
  protected readonly purpose = signal<AnimalPurpose | ''>('');
  protected readonly search = signal('');

  private readonly form = viewChild.required(AnimalFormDialog);

  protected readonly visible = computed(() => {
    const q = this.search().trim().toLowerCase();
    return (this.animals() ?? []).filter(
      (a) =>
        (this.status() === 'All' || a.status === this.status()) &&
        (!this.purpose() || a.purpose === this.purpose()) &&
        (!q || a.tag.toLowerCase().includes(q) || (a.name ?? '').toLowerCase().includes(q) || (a.breed ?? '').toLowerCase().includes(q)),
    );
  });
  protected readonly activeCount = computed(() => (this.animals() ?? []).filter((a) => a.status === 'Active').length);
  protected readonly milkingCount = computed(() => (this.animals() ?? []).filter((a) => a.status === 'Active' && a.milkPerDay !== null).length);
  protected readonly calvingSoon = computed(() => (this.animals() ?? []).filter((a) => a.status === 'Active' && a.expectedCalving !== null).length);

  constructor() {
    effect(() => {
      const id = this.farm.selected()?.id;
      untracked(() => this.load(id));
    });
  }

  protected add(): void {
    this.form().open(null);
  }

  protected onSaved(a: AnimalListItem): void {
    this.notice.set(this.i18n.t('{tag} saved.', { tag: a.tag }));
    this.load(this.farm.selected()?.id);
  }

  protected age(a: AnimalListItem): string {
    const parts = ageParts(a.ageMonths);
    if (!parts) return '-';
    if (parts.unit === 'under-month') return this.i18n.t('Under 1 month');
    return this.i18n.t(parts.unit === 'months' ? '{n} months' : '{n} years', { n: plain(parts.n) });
  }

  protected sexLabel(a: AnimalListItem): string {
    return a.sex === 'Female' ? 'Female' : 'Male';
  }

  protected purposeLabel(p: AnimalPurpose): string {
    return { Fattening: 'Fattening for sale', Dairy: 'Milk', Breeding: 'Breeding' }[p];
  }

  protected setPurpose(event: Event): void {
    this.purpose.set((event.target as HTMLSelectElement).value as AnimalPurpose | '');
  }

  protected setSearch(event: Event): void {
    this.search.set((event.target as HTMLInputElement).value);
  }

  private load(farmId: string | undefined): void {
    this.error.set(null);
    if (!farmId) {
      this.animals.set(null);
      return;
    }
    this.api.animals(farmId).subscribe({ next: (a) => this.animals.set(a), error: (e) => this.error.set(describeError(e)) });
  }
}
