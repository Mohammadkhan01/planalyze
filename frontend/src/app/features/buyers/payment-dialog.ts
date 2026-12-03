import { Component, ElementRef, effect, inject, input, output, signal, untracked, viewChild } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { describeError } from '../../core/api-error';
import { FarmApi } from '../../core/farm-api.service';
import { newId, today } from '../../core/format';
import { AuthService } from '../../core/auth.service';
import { MoneyAccount, isQueued } from '../../core/models';
import { TPipe } from '../../core/t.pipe';

export interface PaymentSaved {
  buyer: string;
  amount: number;
  queued: boolean;
}

/** Records money a buyer hands over on a later day. Shared by the Collect and Buyers pages. */
@Component({
  selector: 'app-payment-dialog',
  imports: [ReactiveFormsModule, TPipe],
  template: `
    <dialog #dlg class="modal" aria-labelledby="pay-h">
      <form class="modal-body" [formGroup]="form" (ngSubmit)="save()" novalidate>
        <h2 id="pay-h">{{ 'A buyer paid money' | t }}</h2>
        <p class="muted small">{{ 'Use this when a buyer gives part of what they owe on a later day.' | t }}</p>
        @if (error(); as message) { <div class="alert error" role="alert">{{ message | t }}</div> }
        <div class="form-grid">
          <div class="field">
            <label for="p-buyer">{{ 'Buyer name' | t }}</label>
            <input id="p-buyer" class="input" formControlName="buyer" list="p-buyer-names" autocomplete="off"
                   [class.invalid]="form.controls.buyer.touched && form.controls.buyer.invalid" />
            <datalist id="p-buyer-names">
              @for (b of buyers(); track b) { <option [value]="b"></option> }
            </datalist>
          </div>
          <div class="field">
            <label for="p-amount">{{ 'Amount' | t }}</label>
            <input id="p-amount" type="number" inputmode="decimal" step="any" min="0" class="input" formControlName="amount"
                   [class.invalid]="form.controls.amount.touched && form.controls.amount.invalid" />
          </div>
          <div class="field"><label for="p-date">{{ 'Date' | t }}</label><input id="p-date" type="date" class="input" formControlName="date" [max]="today()" /></div>
          @if (accounts().length > 1) {
            <div class="field">
              <label for="p-account">{{ 'Received into' | t }}</label>
              <select id="p-account" class="input" formControlName="accountId">
                <option value="">{{ 'Cash in hand' | t }}</option>
                @for (a of accounts(); track a.id) { @if (!a.isDefault) { <option [value]="a.id">{{ a.name }}</option> } }
              </select>
            </div>
          }
          <div class="field"><label for="p-note">{{ 'Note (optional)' | t }}</label><input id="p-note" class="input" formControlName="note" /></div>
        </div>
        <div class="modal-actions">
          <button type="button" class="btn" (click)="dlg.close()">{{ 'Cancel' | t }}</button>
          <button type="submit" class="btn primary" [disabled]="saving()">{{ 'Save payment' | t }}</button>
        </div>
      </form>
    </dialog>
  `,
})
export class PaymentDialog {
  private readonly api = inject(FarmApi);
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly auth = inject(AuthService);
  private readonly dlg = viewChild.required<ElementRef<HTMLDialogElement>>('dlg');

  readonly farmId = input.required<string | undefined>();
  readonly buyers = input<string[]>([]);
  readonly saved = output<PaymentSaved>();

  protected readonly today = today;
  protected readonly accounts = signal<MoneyAccount[]>([]);
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);
  private paymentId = newId();

  protected readonly form = this.fb.group({
    buyer: ['', Validators.required],
    amount: [null as number | null, [Validators.required, Validators.min(0.01)]],
    date: [today(), Validators.required],
    note: [''],
    accountId: [''],
  });

  constructor() {
    effect(() => {
      const id = this.farmId();
      untracked(() => {
        if (id && this.auth.canSeeFinance()) this.api.accounts(id).subscribe({ next: (a) => this.accounts.set(a), error: () => this.accounts.set([]) });
      });
    });
  }

  open(buyer = ''): void {
    this.error.set(null);
    this.paymentId = newId();
    this.form.reset({ buyer, amount: null, date: today(), note: '', accountId: '' });
    this.dlg().nativeElement.showModal();
  }

  protected save(): void {
    const farmId = this.farmId();
    if (!farmId) return;
    if (this.form.invalid) return this.form.markAllAsTouched();
    const v = this.form.getRawValue();
    this.saving.set(true);
    this.error.set(null);
    this.api
      .recordBuyerPayment({ id: this.paymentId, farmId, buyer: v.buyer.trim(), date: v.date, amount: v.amount!, note: v.note.trim() || null, accountId: v.accountId || null })
      .subscribe({
        next: (result) => {
          this.saving.set(false);
          this.dlg().nativeElement.close();
          this.saved.emit({ buyer: v.buyer.trim(), amount: v.amount!, queued: isQueued(result) });
        },
        error: (e) => {
          this.error.set(describeError(e));
          this.saving.set(false);
        },
      });
  }
}
