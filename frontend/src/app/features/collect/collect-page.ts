import { Component, computed, effect, inject, signal, untracked, viewChild } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { didYouMean } from '../../core/buyer-names';
import { describeError } from '../../core/api-error';
import { AuthService } from '../../core/auth.service';
import { FarmApi } from '../../core/farm-api.service';
import { FarmContext } from '../../core/farm-context.service';
import { newId, niceDate, plain, taka, toIso, today } from '../../core/format';
import { I18n } from '../../core/i18n.service';
import { CollectionEntry, CollectionKind, CollectionList, CollectionSuggestions, EnterpriseType, isQueued } from '../../core/models';
import { TPipe } from '../../core/t.pipe';
import { PaymentDialog, PaymentSaved } from '../buyers/payment-dialog';

interface KindInfo {
  kind: CollectionKind;
  label: string;
  unit: string | null;
  enterprises: EnterpriseType[];
  named: boolean;
}

const KINDS: readonly KindInfo[] = [
  { kind: 'Eggs', label: 'Eggs', unit: 'pcs', enterprises: ['Poultry'], named: false },
  { kind: 'Milk', label: 'Milk', unit: 'liter', enterprises: ['Cattle', 'Goat'], named: false },
  { kind: 'Vegetable', label: 'Vegetables', unit: 'kg', enterprises: ['Vegetable'], named: true },
  { kind: 'Other', label: 'Other', unit: null, enterprises: ['Fish', 'Cattle', 'Goat', 'Poultry', 'Vegetable'], named: true },
];

const RANGES = { today: 0, week: 6 } as const;
type Range = keyof typeof RANGES;

@Component({
  selector: 'app-collect-page',
  imports: [ReactiveFormsModule, TPipe, PaymentDialog],
  templateUrl: './collect-page.html',
  styleUrl: './collect-page.scss',
})
export class CollectPage {
  private readonly api = inject(FarmApi);
  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly farm = inject(FarmContext);
  protected readonly auth = inject(AuthService);
  protected readonly i18n = inject(I18n);

  protected readonly taka = taka;
  protected readonly plain = plain;
  protected readonly niceDate = niceDate;
  protected readonly kinds = KINDS;
  protected readonly today = today;

  protected readonly kind = signal<CollectionKind>('Milk');
  protected readonly range = signal<Range>('today');
  protected readonly list = signal<CollectionList | null>(null);
  protected readonly suggestions = signal<CollectionSuggestions>({ buyers: [], vegetables: [] });
  protected readonly loading = signal(false);
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly notice = signal<(() => string) | null>(null);
  protected readonly sold = signal(false);

  protected readonly form = this.fb.group({
    date: [today(), Validators.required],
    quantity: [null as number | null, [Validators.required, Validators.min(0.001)]],
    product: [''],
    unit: ['unit'],
    cycleId: [''],
    note: [''],
    buyer: [''],
    rate: [null as number | null],
    received: [0],
  });

  private readonly tick = signal(0);
  private entryId = newId();
  private readonly payment = viewChild.required(PaymentDialog);

  protected readonly info = computed(() => KINDS.find((k) => k.kind === this.kind())!);

  protected readonly cycleChoices = computed(() => {
    const wanted = this.info().enterprises;
    return this.farm.cycles().filter((c) => c.status === 'Active' && wanted.includes(c.enterprise));
  });

  protected readonly summary = computed(() => {
    this.tick();
    const v = this.form.getRawValue();
    const amount = Math.round((v.quantity ?? 0) * (v.rate ?? 0) * 100) / 100;
    const received = v.received ?? 0;
    return { amount, received, due: amount - received };
  });

  protected readonly rateHint = computed(() => {
    this.tick();
    const name = this.form.controls.buyer.value.trim().toLowerCase();
    const buyer = this.suggestions().buyers.find((b) => b.name.toLowerCase() === name);
    const product = this.productName().toLowerCase();
    return buyer?.rates.find((r) => r.product.toLowerCase() === product)?.rate ?? null;
  });

  protected readonly buyerGuess = computed(() => {
    this.tick();
    return didYouMean(this.form.controls.buyer.value, this.buyerNames());
  });

  protected useBuyer(name: string): void {
    this.form.controls.buyer.setValue(name);
  }

  protected readonly buyerNames = computed(() => this.suggestions().buyers.map((b) => b.name));

  protected readonly showMoney = computed(() => this.list()?.items.some((i) => i.amount !== null) ?? false);

  constructor() {
    this.form.valueChanges.subscribe(() => this.tick.update((n) => n + 1));

    effect(() => {
      const id = this.farm.selected()?.id;
      this.range();
      untracked(() => this.load(id));
    });
    effect(() => {
      const id = this.farm.selected()?.id;
      untracked(() => {
        if (!id) return;
        this.api.collectionSuggestions(id).subscribe({ next: (s) => this.suggestions.set(s) });
      });
    });
    effect(() => {
      const choices = this.cycleChoices();
      this.kind();
      untracked(() => {
        const current = this.form.controls.cycleId.value;
        if (choices.length === 1) this.form.controls.cycleId.setValue(choices[0].id);
        else if (!choices.some((c) => c.id === current)) this.form.controls.cycleId.setValue('');
      });
    });
  }

  protected choose(kind: CollectionKind): void {
    this.kind.set(kind);
    this.error.set(null);
    this.notice.set(null);
    this.form.patchValue({ product: '', unit: KINDS.find((k) => k.kind === kind)?.unit ?? 'unit', quantity: null });
    this.form.controls.quantity.markAsUntouched();
  }

  protected useRate(): void {
    const rate = this.rateHint();
    if (rate !== null) this.form.controls.rate.setValue(rate);
  }

  protected productName(): string {
    const info = this.info();
    return info.named ? this.form.controls.product.value.trim() : info.kind === 'Milk' ? 'Milk' : 'Eggs';
  }

  protected save(): void {
    const farmId = this.farm.selected()?.id;
    if (!farmId) return;
    const v = this.form.getRawValue();
    const info = this.info();
    this.error.set(null);
    this.notice.set(null);

    if (this.form.controls.quantity.invalid || this.form.controls.date.invalid) return this.form.markAllAsTouched();
    if (info.named && !v.product.trim()) {
      this.error.set('Enter the name of what was collected.');
      return;
    }
    if (this.sold()) {
      if (!v.buyer.trim()) return this.fail('Enter the buyer\'s name.');
      if (!v.cycleId) return this.fail('Choose the cycle this was taken from, so the sale is counted in its profit.');
      if (!v.rate || v.rate <= 0) return this.fail('Enter the rate per unit so the amount due can be worked out.');
      if ((v.received ?? 0) > this.summary().amount) return this.fail('The money received cannot be more than the amount for this sale.');
    }

    const money = this.sold() ? this.summary() : null;
    this.saving.set(true);
    this.api
      .createCollection({
        id: this.entryId,
        farmId,
        cycleId: v.cycleId || null,
        date: v.date,
        kind: info.kind,
        product: info.named ? v.product.trim() : null,
        quantity: v.quantity!,
        unit: info.unit ? null : v.unit.trim() || 'unit',
        note: v.note.trim() || null,
        buyer: this.sold() ? v.buyer.trim() : null,
        rate: this.sold() ? v.rate : null,
        amountReceived: this.sold() ? v.received ?? 0 : null,
      })
      .subscribe({
        next: (entry) => {
          this.saving.set(false);
          if (isQueued(entry)) {
            this.notice.set(() => this.i18n.t('Saved on this phone: {qty} {unit} of {name}. It will be sent when you are online.', {
              qty: v.quantity!, unit: this.i18n.t(info.unit ?? (v.unit.trim() || 'unit')), name: this.i18n.t(info.named ? v.product.trim() : info.label),
            }));
          } else {
            this.notice.set(this.savedMessage(entry, money));
          }
          this.entryId = newId();
          this.form.patchValue({ quantity: null, note: '', received: 0, ...(info.named ? { product: '' } : {}) });
          this.form.controls.quantity.markAsUntouched();
          this.load(farmId);
          this.api.collectionSuggestions(farmId).subscribe({ next: (s) => this.suggestions.set(s) });
        },
        error: (e) => {
          this.error.set(describeError(e));
          this.saving.set(false);
        },
      });
  }

  protected openPayment(): void {
    this.payment().open();
  }

  protected onPaymentSaved(p: PaymentSaved): void {
    this.notice.set(() =>
      this.i18n.t(p.queued ? 'Saved on this phone: payment of {amount} from {buyer}. It will be sent when you are online.' : 'Payment of {amount} from {buyer} recorded.', {
        amount: taka(p.amount), buyer: p.buyer,
      }));
    const farmId = this.farm.selected()?.id;
    if (farmId) this.api.collectionSuggestions(farmId).subscribe({ next: (s) => this.suggestions.set(s) });
  }

  protected rangeLabelKey(): string {
    return this.range() === 'today' ? "Today's collections" : 'Collections in the last 7 days';
  }

  protected kindLabel(entry: CollectionEntry): string {
    return entry.kind === 'Vegetable' || entry.kind === 'Other' ? entry.product : entry.kind;
  }

  private fail(message: string): void {
    this.error.set(message);
  }

  private savedMessage(entry: CollectionEntry, money: { amount: number; received: number; due: number } | null): () => string {
    return () => {
      const base = this.i18n.t('Saved: {qty} {unit} of {name}.', {
        qty: entry.quantity,
        unit: this.i18n.t(entry.unit),
        name: this.i18n.t(entry.product),
      });
      if (entry.buyer === null || money === null) return base;
      return `${base} ${this.i18n.t('Sold to {buyer}: amount {amount}, received {received}, still due {due}.', {
        buyer: entry.buyer, amount: taka(money.amount), received: taka(money.received), due: taka(money.due),
      })}`;
    };
  }

  private load(farmId: string | undefined): void {
    if (!farmId) {
      this.list.set(null);
      return;
    }
    const now = new Date();
    const from = toIso(new Date(now.getFullYear(), now.getMonth(), now.getDate() - RANGES[this.range()]));
    this.loading.set(true);
    this.api.collections(farmId, from, today()).subscribe({
      next: (l) => {
        this.list.set(l);
        this.loading.set(false);
      },
      error: (e) => {
        this.error.set(describeError(e));
        this.loading.set(false);
      },
    });
  }
}
