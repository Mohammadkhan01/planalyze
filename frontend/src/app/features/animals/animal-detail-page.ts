import { Component, ElementRef, computed, effect, inject, signal, untracked, viewChild } from '@angular/core';
import { FormArray, FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { toSignal } from '@angular/core/rxjs-interop';
import { Observable, map } from 'rxjs';
import { describeError } from '../../core/api-error';
import { addDays, ageParts, ageText, chartPoints, gestationDays } from '../../core/animal-format';
import { AuthService } from '../../core/auth.service';
import { FarmApi } from '../../core/farm-api.service';
import { FarmContext } from '../../core/farm-context.service';
import { newId, niceDate, plain, taka, today } from '../../core/format';
import { I18n } from '../../core/i18n.service';
import { AnimalDetail, AnimalEvent, AnimalEventKind, AnimalListItem, AnimalStatus, MilkSession, isQueued } from '../../core/models';
import { OfflineQueue } from '../../core/offline-queue.service';
import { TPipe } from '../../core/t.pipe';
import { AnimalFormDialog } from './animal-form-dialog';

type Dialog = 'weight' | 'milk' | 'event' | 'exit';

@Component({
  selector: 'app-animal-detail-page',
  imports: [ReactiveFormsModule, RouterLink, TPipe, AnimalFormDialog],
  templateUrl: './animal-detail-page.html',
  styleUrl: './animal-detail-page.scss',
})
export class AnimalDetailPage {
  private readonly api = inject(FarmApi);
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly queue = inject(OfflineQueue);
  protected readonly farm = inject(FarmContext);
  protected readonly auth = inject(AuthService);
  protected readonly i18n = inject(I18n);

  protected readonly plain = plain;
  protected readonly taka = taka;
  protected readonly niceDate = niceDate;
  protected readonly today = today;

  private readonly id = toSignal(inject(ActivatedRoute).paramMap.pipe(map((p) => p.get('id'))), { initialValue: null });
  protected readonly animal = signal<AnimalDetail | null>(null);
  protected readonly siblings = signal<AnimalListItem[]>([]);
  protected readonly error = signal<string | null>(null);
  protected readonly formError = signal<string | null>(null);
  protected readonly notice = signal<string | null>(null);
  protected readonly saving = signal(false);
  protected readonly eventKind = signal<AnimalEventKind>('Breeding');
  protected readonly exitStatus = signal<'Sold' | 'Dead'>('Sold');

  private readonly weightDialog = viewChild.required<ElementRef<HTMLDialogElement>>('weightDialog');
  private readonly milkDialog = viewChild.required<ElementRef<HTMLDialogElement>>('milkDialog');
  private readonly eventDialog = viewChild.required<ElementRef<HTMLDialogElement>>('eventDialog');
  private readonly exitDialog = viewChild.required<ElementRef<HTMLDialogElement>>('exitDialog');
  private readonly editDialog = viewChild.required(AnimalFormDialog);
  private entryId = newId();

  protected readonly active = computed(() => this.animal()?.summary.status === 'Active');
  protected readonly female = computed(() => this.animal()?.summary.sex === 'Female');
  protected readonly chart = computed(() => chartPoints((this.animal()?.weights ?? []).map((w) => ({ date: w.date, kg: w.kg })), 320, 110));
  protected readonly expectedFromForm = signal<string | null>(null);

  protected readonly weightForm = this.fb.group({
    date: [today(), Validators.required],
    kg: [null as number | null, [Validators.required, Validators.min(0.1), Validators.max(2000)]],
    note: [''],
  });
  protected readonly milkForm = this.fb.group({
    date: [today(), Validators.required],
    session: ['Morning' as MilkSession, Validators.required],
    litres: [null as number | null, [Validators.required, Validators.min(0.01), Validators.max(100)]],
  });
  protected readonly eventForm = this.fb.group({
    kind: ['Breeding' as AnimalEventKind, Validators.required],
    date: [today(), Validators.required],
    detail: [''],
    method: ['AI'],
    note: [''],
    calves: this.fb.array([this.calfGroup()]),
  });
  protected readonly exitForm = this.fb.group({
    status: ['Sold' as 'Sold' | 'Dead', Validators.required],
    date: [today(), Validators.required],
    buyer: [''],
    price: [null as number | null],
    amountReceived: [null as number | null],
  });

  protected get calves(): FormArray {
    return this.eventForm.controls.calves;
  }

  constructor() {
    effect(() => {
      const id = this.id();
      untracked(() => this.load(id));
    });
    effect(() => {
      this.queue.sentCount();
      untracked(() => this.load(this.id()));
    });
    this.eventForm.controls.kind.valueChanges.subscribe((k) => {
      this.eventKind.set(k);
      this.updateExpected();
    });
    this.eventForm.controls.date.valueChanges.subscribe(() => this.updateExpected());
    this.exitForm.controls.status.valueChanges.subscribe((s) => this.exitStatus.set(s));
  }

  protected age(): string {
    return ageText(ageParts(this.animal()?.summary.ageMonths), (k, v) => this.i18n.t(k, v));
  }

  protected purposeLabel(p: string): string {
    return ({ Fattening: 'Fattening for sale', Dairy: 'Milk', Breeding: 'Breeding' } as Record<string, string>)[p] ?? p;
  }

  protected relativeLabel(r: { tag: string; name: string | null }): string {
    return r.name ? `${r.tag} (${r.name})` : r.tag;
  }

  protected eventTitle(kind: AnimalEventKind): string {
    return { Breeding: 'Bred', Calving: 'Calved', Note: 'Note' }[kind];
  }

  protected eventText(e: AnimalEvent): string {
    const parts: string[] = [];
    if (e.detail) parts.push(e.detail);
    if (e.method) parts.push(e.method === 'AI' ? this.i18n.t('Artificial insemination') : e.method === 'Natural' ? this.i18n.t('Natural service') : e.method);
    if (e.expectedCalving) parts.push(`${this.i18n.t('Due')} ${niceDate(e.expectedCalving)}`);
    if (e.calves) parts.push(this.i18n.t('{n} born', { n: e.calves }));
    if (e.note) parts.push(e.note);
    return parts.join(' · ');
  }

  protected open(which: Dialog): void {
    this.entryId = newId();
    this.formError.set(null);
    if (which === 'weight') {
      this.weightForm.reset({ date: today(), kg: null, note: '' });
      this.weightDialog().nativeElement.showModal();
    } else if (which === 'milk') {
      this.milkForm.reset({ date: today(), session: new Date().getHours() < 12 ? 'Morning' : 'Evening', litres: null });
      this.milkDialog().nativeElement.showModal();
    } else if (which === 'event') {
      this.eventForm.reset({ kind: this.female() ? 'Breeding' : 'Note', date: today(), detail: '', method: 'AI', note: '' });
      this.eventKind.set(this.eventForm.controls.kind.value);
      this.calves.clear();
      this.calves.push(this.calfGroup());
      this.updateExpected();
      this.eventDialog().nativeElement.showModal();
    } else {
      this.exitForm.reset({ status: 'Sold', date: today(), buyer: '', price: null, amountReceived: null });
      this.exitStatus.set('Sold');
      this.exitDialog().nativeElement.showModal();
    }
  }

  protected edit(): void {
    const a = this.animal();
    if (a) this.editDialog().open(a);
  }

  protected closeDialogs(): void {
    for (const d of [this.weightDialog(), this.milkDialog(), this.eventDialog(), this.exitDialog()]) d.nativeElement.close();
  }

  protected addCalf(): void {
    if (this.calves.length < 4) this.calves.push(this.calfGroup());
  }

  protected removeCalf(index: number): void {
    if (this.calves.length > 1) this.calves.removeAt(index);
  }

  protected saveWeight(): void {
    const a = this.animal();
    if (!a) return;
    if (this.weightForm.invalid) return this.weightForm.markAllAsTouched();
    const v = this.weightForm.getRawValue();
    this.run(this.api.addAnimalWeight(a.summary.id, { id: this.entryId, date: v.date, kg: v.kg!, note: v.note.trim() || null }), (result) => {
      this.notice.set(this.i18n.t(isQueued(result) ? 'Saved on this phone: {kg} kg. It will be sent when you are online.' : 'Weight saved: {kg} kg.', { kg: plain(v.kg!) }));
    });
  }

  protected saveMilk(): void {
    const a = this.animal();
    if (!a) return;
    if (this.milkForm.invalid) return this.milkForm.markAllAsTouched();
    const v = this.milkForm.getRawValue();
    this.run(this.api.addAnimalMilk(a.summary.id, { id: this.entryId, date: v.date, session: v.session, litres: v.litres! }), () => {
      this.notice.set(this.i18n.t('Milk saved: {litres} litres.', { litres: plain(v.litres!) }));
    });
  }

  protected saveEvent(): void {
    const a = this.animal();
    if (!a) return;
    if (this.eventForm.invalid) return this.eventForm.markAllAsTouched();
    const v = this.eventForm.getRawValue();
    const calving = v.kind === 'Calving';
    const calves = calving
      ? (v.calves as { tag: string; sex: 'Female' | 'Male'; birthKg: number | null }[]).filter((c) => c.tag.trim())
      : [];
    this.run(
      this.api.addAnimalEvent(a.summary.id, {
        id: this.entryId,
        date: v.date,
        kind: v.kind,
        detail: v.kind === 'Breeding' ? v.detail.trim() || null : null,
        method: v.kind === 'Breeding' ? v.method || null : null,
        note: v.note.trim() || null,
        calfCount: calving && calves.length > 0 ? calves.length : null,
        calves: calving && calves.length > 0 ? calves.map((c) => ({ id: newId(), tag: c.tag.trim(), sex: c.sex, birthKg: c.birthKg })) : null,
      }),
      () => this.notice.set(this.i18n.t('Saved.')),
    );
  }

  protected saveExit(): void {
    const a = this.animal();
    if (!a) return;
    const v = this.exitForm.getRawValue();
    const sold = v.status === 'Sold';
    const message = sold ? 'Mark {tag} as sold?' : 'Mark {tag} as died?';
    if (!confirm(this.i18n.t(message, { tag: a.summary.tag }))) return;
    this.run(
      this.api.exitAnimal(a.summary.id, {
        id: this.entryId,
        status: v.status,
        date: v.date,
        buyer: sold && this.auth.canSeeFinance() ? v.buyer.trim() || null : null,
        price: sold && this.auth.canSeeFinance() ? v.price : null,
        amountReceived: sold && this.auth.canSeeFinance() ? v.amountReceived : null,
      }),
      () => this.notice.set(this.i18n.t(sold ? '{tag} marked as sold.' : '{tag} marked as died.', { tag: a.summary.tag })),
    );
  }

  protected deleteWeight(id: string): void {
    if (!confirm(this.i18n.t('Delete this weighing?'))) return;
    this.api.deleteAnimalWeight(id).subscribe({ next: () => this.load(this.id()), error: (e) => this.error.set(describeError(e)) });
  }

  protected statusLabel(s: AnimalStatus): string {
    return { Active: 'On the farm', Sold: 'Sold', Dead: 'Died' }[s];
  }

  private updateExpected(): void {
    const a = this.animal();
    const v = this.eventForm.getRawValue();
    this.expectedFromForm.set(a && v.kind === 'Breeding' && v.date ? addDays(v.date, gestationDays(a.summary.species)) : null);
  }

  private calfGroup() {
    return this.fb.group({
      tag: [''],
      sex: ['Female' as 'Female' | 'Male'],
      birthKg: [null as number | null],
    });
  }

  private run<T>(call: Observable<T>, done: (result: T) => void): void {
    this.saving.set(true);
    this.formError.set(null);
    call.subscribe({
      next: (result) => {
        this.saving.set(false);
        this.closeDialogs();
        done(result);
        this.load(this.id());
      },
      error: (e) => {
        this.formError.set(describeError(e));
        this.saving.set(false);
      },
    });
  }

  private load(id: string | null): void {
    if (!id) return;
    this.error.set(null);
    this.api.animal(id).subscribe({
      next: (a) => {
        this.animal.set(a);
        const farmId = this.farm.selected()?.id;
        if (farmId) this.api.animals(farmId).subscribe({ next: (list) => this.siblings.set(list) });
      },
      error: (e) => this.error.set(describeError(e)),
    });
  }
}
