import { Component, ElementRef, computed, effect, inject, signal, untracked, viewChild } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { describeError } from '../../core/api-error';
import { AuthService } from '../../core/auth.service';
import { FarmApi } from '../../core/farm-api.service';
import { FarmContext } from '../../core/farm-context.service';
import { newId, niceDate, plain, taka, today } from '../../core/format';
import { I18n } from '../../core/i18n.service';
import { LIVESTOCK_KINDS, LivestockEvent, LivestockEventKind, LivestockSummary, isQueued } from '../../core/models';
import { OfflineQueue } from '../../core/offline-queue.service';
import { TPipe } from '../../core/t.pipe';

@Component({
  selector: 'app-livestock-page',
  imports: [ReactiveFormsModule, TPipe],
  templateUrl: './livestock-page.html',
})
export class LivestockPage {
  private readonly api = inject(FarmApi);
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly queue = inject(OfflineQueue);
  protected readonly farm = inject(FarmContext);
  protected readonly auth = inject(AuthService);
  protected readonly i18n = inject(I18n);

  protected readonly kinds = LIVESTOCK_KINDS;
  protected readonly plain = plain;
  protected readonly taka = taka;
  protected readonly niceDate = niceDate;
  protected readonly today = today;

  protected readonly summary = signal<LivestockSummary[] | null>(null);
  protected readonly events = signal<LivestockEvent[]>([]);
  protected readonly error = signal<string | null>(null);
  protected readonly formError = signal<string | null>(null);
  protected readonly notice = signal<(() => string) | null>(null);
  protected readonly saving = signal(false);

  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  private entryId = newId();

  protected readonly form = this.fb.group({
    cycleId: ['', Validators.required],
    kind: ['Death' as LivestockEventKind, Validators.required],
    count: [null as number | null, [Validators.required, Validators.min(1)]],
    date: [today(), Validators.required],
    note: [''],
    buyer: [''],
    rate: [null as number | null],
    received: [0],
  });

  protected readonly kind = signal<LivestockEventKind>('Death');
  protected readonly selling = computed(() => this.kind() === 'Sold' && this.auth.canSeeFinance());
  protected readonly total = signal(0);
  protected readonly totalHeads = computed(() => (this.summary() ?? []).reduce((n, s) => n + s.current, 0));
  protected readonly totalDeaths = computed(() => (this.summary() ?? []).reduce((n, s) => n + s.deaths, 0));

  constructor() {
    effect(() => {
      const id = this.farm.selected()?.id;
      untracked(() => this.load(id));
    });
    effect(() => {
      this.queue.sentCount();
      untracked(() => this.load(this.farm.selected()?.id));
    });
    this.form.controls.kind.valueChanges.subscribe((k) => this.kind.set(k));
    this.form.valueChanges.subscribe((v) => this.total.set((v.count ?? 0) * (v.rate ?? 0)));
  }

  protected open(cycleId?: string, kind: LivestockEventKind = 'Death'): void {
    const list = this.summary() ?? [];
    this.entryId = newId();
    this.formError.set(null);
    this.form.reset({ cycleId: cycleId ?? (list.length === 1 ? list[0].cycleId : ''), kind, count: null, date: today(), note: '', buyer: '', rate: null, received: 0 });
    this.kind.set(kind);
    this.dialog().nativeElement.showModal();
  }

  protected close(): void {
    this.dialog().nativeElement.close();
  }

  protected kindLabel(k: LivestockEventKind): string {
    return {
      Birth: 'Born', Purchase: 'Bought', Death: 'Died', Sold: 'Sold', Slaughtered: 'Slaughtered', Lost: 'Lost or stolen',
    }[k];
  }

  protected isGain(k: LivestockEventKind): boolean {
    return k === 'Birth' || k === 'Purchase';
  }

  protected save(): void {
    if (this.form.invalid) return this.form.markAllAsTouched();
    const v = this.form.getRawValue();
    const selling = this.selling();
    if (selling && v.buyer.trim() && !(v.rate && v.rate > 0)) {
      this.formError.set('Enter the price per head to record a sale to a buyer.');
      return;
    }
    this.saving.set(true);
    this.formError.set(null);
    this.api
      .recordLivestockEvent({
        id: this.entryId,
        cycleId: v.cycleId,
        date: v.date,
        kind: v.kind,
        count: v.count!,
        note: v.note.trim() || null,
        buyer: selling && v.rate ? v.buyer.trim() || null : null,
        ratePerHead: selling && v.rate ? v.rate : null,
        amountReceived: selling && v.rate ? v.received ?? 0 : null,
      })
      .subscribe({
        next: (result) => {
          this.saving.set(false);
          this.close();
          const label = this.i18n.t(this.kindLabel(v.kind));
          this.notice.set(() =>
            this.i18n.t(isQueued(result) ? 'Saved on this phone: {n} {what}. It will be sent when you are online.' : 'Saved: {n} {what}.', { n: plain(v.count), what: label.toLowerCase() }),
          );
          this.load(this.farm.selected()?.id);
        },
        error: (e) => {
          this.formError.set(describeError(e));
          this.saving.set(false);
        },
      });
  }

  protected remove(e: LivestockEvent): void {
    if (!confirm(this.i18n.t('Delete this entry?'))) return;
    this.api.deleteLivestockEvent(e.id).subscribe({
      next: () => this.load(this.farm.selected()?.id),
      error: (err) => this.error.set(describeError(err)),
    });
  }

  private load(farmId: string | undefined): void {
    if (!farmId) {
      this.summary.set(null);
      return;
    }
    this.error.set(null);
    this.api.livestockSummary(farmId).subscribe({
      next: (s) => this.summary.set(s),
      error: (e) => this.error.set(describeError(e)),
    });
    this.api.livestockEvents(farmId, 30).subscribe({ next: (e) => this.events.set(e) });
  }
}
