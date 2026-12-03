import { Component, ElementRef, computed, inject, input, output, signal, viewChild } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { describeError } from '../../core/api-error';
import { AuthService } from '../../core/auth.service';
import { FarmApi } from '../../core/farm-api.service';
import { newId, today } from '../../core/format';
import { ANIMAL_PURPOSES, AnimalDetail, AnimalListItem, AnimalPurpose, AnimalSex, Cycle, EnterpriseType } from '../../core/models';
import { TPipe } from '../../core/t.pipe';

/** Adds an animal, or edits one. Shared by the animal list and the animal page. */
@Component({
  selector: 'app-animal-form-dialog',
  imports: [ReactiveFormsModule, TPipe],
  template: `
    <dialog #dlg class="modal wide" aria-labelledby="af-h">
      <form class="modal-body" [formGroup]="form" (ngSubmit)="save()" novalidate>
        <h2 id="af-h">{{ editing() ? ('Edit animal' | t) : ('Add an animal' | t) }}</h2>
        @if (error(); as message) { <div class="alert error" role="alert">{{ message | t }}</div> }
        <div class="form-grid">
          <div class="field">
            <label for="af-species">{{ 'Kind' | t }}</label>
            <select id="af-species" class="input" formControlName="species">
              <option value="Cattle">{{ 'Cattle' | t }}</option>
              <option value="Goat">{{ 'Goat' | t }}</option>
            </select>
          </div>
          <div class="field">
            <label for="af-tag">{{ 'Tag or number' | t }}</label>
            <input id="af-tag" class="input" formControlName="tag" maxlength="30" [class.invalid]="form.controls.tag.touched && form.controls.tag.invalid" />
            <span class="hint">{{ 'The number on its ear tag. Each animal on the farm needs its own.' | t }}</span>
          </div>
          <div class="field"><label for="af-name">{{ 'Name (optional)' | t }}</label><input id="af-name" class="input" formControlName="name" maxlength="60" /></div>
          <div class="field">
            <label for="af-sex">{{ 'Male or female' | t }}</label>
            <select id="af-sex" class="input" formControlName="sex">
              <option value="Female">{{ 'Female' | t }}</option>
              <option value="Male">{{ 'Male' | t }}</option>
            </select>
          </div>
          <div class="field"><label for="af-breed">{{ 'Breed (optional)' | t }}</label><input id="af-breed" class="input" formControlName="breed" maxlength="60" /></div>
          <div class="field"><label for="af-birth">{{ 'Date of birth (optional)' | t }}</label><input id="af-birth" type="date" class="input" formControlName="birthDate" [max]="today()" /></div>
          <div class="field">
            <label for="af-purpose">{{ 'What is it kept for?' | t }}</label>
            <select id="af-purpose" class="input" formControlName="purpose">
              @for (p of purposes; track p) { <option [value]="p">{{ purposeLabel(p) | t }}</option> }
            </select>
          </div>
          <div class="field">
            <label for="af-cycle">{{ 'Batch (optional)' | t }}</label>
            <select id="af-cycle" class="input" formControlName="cycleId">
              <option value="">{{ 'Not in a batch' | t }}</option>
              @for (c of batches(); track c.id) { <option [value]="c.id">{{ c.name }}</option> }
            </select>
            <span class="hint">{{ 'Link it to a batch so a sale or death updates the head count and the books.' | t }}</span>
          </div>
        </div>

        <h3>{{ 'Parents' | t }}</h3>
        <div class="form-grid">
          <div class="field">
            <label for="af-sire">{{ 'Father in this app' | t }}</label>
            <select id="af-sire" class="input" formControlName="sireId">
              <option value="">{{ 'Not listed' | t }}</option>
              @for (a of fathers(); track a.id) { <option [value]="a.id">{{ a.tag }}{{ a.name ? ' - ' + a.name : '' }}</option> }
            </select>
          </div>
          <div class="field"><label for="af-sire-t">{{ 'Father, if not listed' | t }}</label><input id="af-sire-t" class="input" formControlName="sireText" maxlength="80" /></div>
          <div class="field">
            <label for="af-dam">{{ 'Mother in this app' | t }}</label>
            <select id="af-dam" class="input" formControlName="damId">
              <option value="">{{ 'Not listed' | t }}</option>
              @for (a of mothers(); track a.id) { <option [value]="a.id">{{ a.tag }}{{ a.name ? ' - ' + a.name : '' }}</option> }
            </select>
          </div>
          <div class="field"><label for="af-dam-t">{{ 'Mother, if not listed' | t }}</label><input id="af-dam-t" class="input" formControlName="damText" maxlength="80" /></div>
        </div>

        @if (auth.canSeeFinance()) {
          <h3>{{ 'Money' | t }}</h3>
          <div class="form-grid">
            <div class="field"><label for="af-acq">{{ 'Date bought or arrived (optional)' | t }}</label><input id="af-acq" type="date" class="input" formControlName="acquiredDate" [max]="today()" /></div>
            <div class="field"><label for="af-buy">{{ 'Price paid (optional)' | t }}</label><input id="af-buy" type="number" inputmode="decimal" min="0" step="any" class="input" formControlName="purchasePrice" /></div>
            <div class="field">
              <label for="af-target">{{ 'Price you hope to get (optional)' | t }}</label>
              <input id="af-target" type="number" inputmode="decimal" min="0" step="any" class="input" formControlName="targetPrice" />
              <span class="hint">{{ 'Used by the Eid sale planner when you set it.' | t }}</span>
            </div>
          </div>
        }
        <div class="field"><label for="af-note">{{ 'Note (optional)' | t }}</label><input id="af-note" class="input" formControlName="note" maxlength="300" /></div>

        <div class="modal-actions">
          <button type="button" class="btn" (click)="dlg.close()">{{ 'Cancel' | t }}</button>
          <button type="submit" class="btn primary" [disabled]="saving()">{{ 'Save' | t }}</button>
        </div>
      </form>
    </dialog>
  `,
})
export class AnimalFormDialog {
  private readonly api = inject(FarmApi);
  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly auth = inject(AuthService);
  private readonly dlg = viewChild.required<ElementRef<HTMLDialogElement>>('dlg');

  readonly farmId = input.required<string | undefined>();
  readonly animals = input<AnimalListItem[]>([]);
  readonly cycles = input<Cycle[]>([]);
  readonly saved = output<AnimalListItem>();

  protected readonly purposes = ANIMAL_PURPOSES;
  protected readonly today = today;
  protected readonly editing = signal<AnimalDetail | null>(null);
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);
  private readonly species = signal<EnterpriseType>('Cattle');
  private readonly ownId = signal<string | null>(null);
  private animalId = newId();

  protected readonly form = this.fb.group({
    species: ['Cattle' as EnterpriseType, Validators.required],
    tag: ['', [Validators.required, Validators.maxLength(30)]],
    name: [''],
    sex: ['Female' as AnimalSex, Validators.required],
    breed: [''],
    birthDate: [''],
    purpose: ['Dairy' as AnimalPurpose, Validators.required],
    cycleId: [''],
    sireId: [''],
    sireText: [''],
    damId: [''],
    damText: [''],
    acquiredDate: [''],
    purchasePrice: [null as number | null],
    targetPrice: [null as number | null],
    note: [''],
  });

  protected readonly fathers = computed(() => this.relatives('Male'));
  protected readonly mothers = computed(() => this.relatives('Female'));
  protected readonly batches = computed(() => this.cycles().filter((c) => c.enterprise === this.species() && (c.status === 'Active' || c.id === this.editing()?.summary.cycleId)));

  constructor() {
    this.form.controls.species.valueChanges.subscribe((s) => {
      this.species.set(s);
      this.form.patchValue({ cycleId: '', sireId: '', damId: '' });
    });
  }

  open(existing: AnimalDetail | null): void {
    this.error.set(null);
    this.editing.set(existing);
    this.ownId.set(existing?.summary.id ?? null);
    this.animalId = newId();
    if (existing) {
      const s = existing.summary;
      this.species.set(s.species);
      this.form.reset({
        species: s.species, tag: s.tag, name: s.name ?? '', sex: s.sex, breed: s.breed ?? '', birthDate: existing.birthDate ?? '', purpose: s.purpose,
        cycleId: s.cycleId ?? '', sireId: existing.sireId ?? '', sireText: existing.sireText ?? '', damId: existing.damId ?? '', damText: existing.damText ?? '',
        acquiredDate: existing.acquiredDate ?? '', purchasePrice: existing.purchasePrice, targetPrice: existing.targetPrice, note: existing.note ?? '',
      });
    } else {
      this.species.set('Cattle');
      this.form.reset({
        species: 'Cattle', tag: '', name: '', sex: 'Female', breed: '', birthDate: '', purpose: 'Dairy', cycleId: '', sireId: '', sireText: '', damId: '', damText: '',
        acquiredDate: '', purchasePrice: null, targetPrice: null, note: '',
      });
    }
    this.form.controls.species.enable();
    if (existing) this.form.controls.species.disable();
    this.dlg().nativeElement.showModal();
  }

  protected purposeLabel(p: AnimalPurpose): string {
    return { Fattening: 'Fattening for sale', Dairy: 'Milk', Breeding: 'Breeding' }[p];
  }

  protected save(): void {
    const farmId = this.farmId();
    if (!farmId) return;
    if (this.form.invalid) return this.form.markAllAsTouched();
    const v = this.form.getRawValue();
    const existing = this.editing();
    const finance = this.auth.canSeeFinance();
    const body = {
      farmId,
      species: v.species,
      tag: v.tag.trim(),
      name: v.name.trim() || null,
      sex: v.sex,
      breed: v.breed.trim() || null,
      birthDate: v.birthDate || null,
      purpose: v.purpose,
      sireId: v.sireId || null,
      damId: v.damId || null,
      sireText: v.sireText.trim() || null,
      damText: v.damText.trim() || null,
      acquiredDate: finance ? v.acquiredDate || null : existing?.acquiredDate ?? null,
      purchasePrice: finance ? v.purchasePrice : existing?.purchasePrice ?? null,
      targetPrice: finance ? v.targetPrice : existing?.targetPrice ?? null,
      cycleId: v.cycleId || null,
      note: v.note.trim() || null,
    };
    this.saving.set(true);
    this.error.set(null);
    const call = existing ? this.api.updateAnimal(existing.summary.id, body) : this.api.createAnimal({ ...body, id: this.animalId });
    call.subscribe({
      next: (saved) => {
        this.saving.set(false);
        this.dlg().nativeElement.close();
        this.saved.emit(saved);
      },
      error: (e) => {
        this.error.set(describeError(e));
        this.saving.set(false);
      },
    });
  }

  private relatives(sex: AnimalSex): AnimalListItem[] {
    return this.animals().filter((a) => a.sex === sex && a.species === this.species() && a.id !== this.ownId());
  }
}
