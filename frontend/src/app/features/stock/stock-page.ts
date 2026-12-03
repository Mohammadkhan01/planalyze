import { Component, ElementRef, computed, effect, inject, signal, untracked, viewChild } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { describeError } from '../../core/api-error';
import { AuthService } from '../../core/auth.service';
import { saveFile } from '../../core/download';
import { FarmApi } from '../../core/farm-api.service';
import { FarmContext } from '../../core/farm-context.service';
import { newId, niceDate, plain, taka, today } from '../../core/format';
import { I18n } from '../../core/i18n.service';
import { Cycle, MoneyAccount, STOCK_CATEGORIES, StockItem, StockMovement, StockMovementKind, isQueued } from '../../core/models';
import { OfflineQueue } from '../../core/offline-queue.service';
import { TPipe } from '../../core/t.pipe';

@Component({
  selector: 'app-stock-page',
  imports: [ReactiveFormsModule, TPipe],
  templateUrl: './stock-page.html',
})
export class StockPage {
  private readonly api = inject(FarmApi);
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly queue = inject(OfflineQueue);
  protected readonly farm = inject(FarmContext);
  protected readonly auth = inject(AuthService);
  protected readonly i18n = inject(I18n);

  protected readonly categories = STOCK_CATEGORIES;
  protected readonly plain = plain;
  protected readonly taka = taka;
  protected readonly niceDate = niceDate;
  protected readonly today = today;

  protected readonly items = signal<StockItem[] | null>(null);
  protected readonly history = signal<StockMovement[]>([]);
  protected readonly cycles = signal<Cycle[]>([]);
  protected readonly accounts = signal<MoneyAccount[]>([]);
  protected readonly error = signal<string | null>(null);
  protected readonly formError = signal<string | null>(null);
  protected readonly notice = signal<(() => string) | null>(null);
  protected readonly saving = signal(false);
  protected readonly editing = signal<StockItem | null>(null);

  private readonly moveDialog = viewChild.required<ElementRef<HTMLDialogElement>>('moveDialog');
  private readonly itemDialog = viewChild.required<ElementRef<HTMLDialogElement>>('itemDialog');
  private moveId = newId();

  protected readonly lowCount = computed(() => (this.items() ?? []).filter((i) => i.isLow).length);

  protected readonly moveForm = this.fb.group({
    itemId: ['', Validators.required],
    kind: ['Use' as StockMovementKind, Validators.required],
    quantity: [null as number | null, Validators.required],
    date: [today(), Validators.required],
    cycleId: [''],
    totalCost: [null as number | null],
    supplier: [''],
    paidNow: [null as number | null],
    accountId: [''],
    recordAsExpense: [true],
    note: [''],
  });
  protected readonly kind = signal<StockMovementKind>('Use');
  protected readonly chosen = computed(() => (this.items() ?? []).find((i) => i.id === this.moveItem()));
  private readonly moveItem = signal('');

  protected readonly itemForm = this.fb.group({
    name: ['', Validators.required],
    category: ['Feed' as StockItem['category'], Validators.required],
    unit: ['kg', Validators.required],
    reorderLevel: [0, [Validators.required, Validators.min(0)]],
  });

  constructor() {
    effect(() => {
      const id = this.farm.selected()?.id;
      untracked(() => this.load(id));
    });
    effect(() => {
      this.queue.sentCount();
      untracked(() => this.load(this.farm.selected()?.id));
    });
    this.moveForm.controls.kind.valueChanges.subscribe((k) => this.kind.set(k));
    this.moveForm.controls.itemId.valueChanges.subscribe((id) => this.moveItem.set(id));
  }

  protected openMove(kind: StockMovementKind, itemId = ''): void {
    this.moveId = newId();
    this.formError.set(null);
    this.moveForm.reset({ itemId, kind, quantity: null, date: today(), cycleId: '', totalCost: null, supplier: '', paidNow: null, accountId: '', recordAsExpense: true, note: '' });
    this.kind.set(kind);
    this.moveItem.set(itemId);
    this.moveDialog().nativeElement.showModal();
  }

  protected openItem(item: StockItem | null): void {
    this.editing.set(item);
    this.formError.set(null);
    this.itemForm.reset(item ? { name: item.name, category: item.category, unit: item.unit, reorderLevel: item.reorderLevel } : { name: '', category: 'Feed', unit: 'kg', reorderLevel: 0 });
    this.itemDialog().nativeElement.showModal();
  }

  protected closeMove(): void {
    this.moveDialog().nativeElement.close();
  }

  protected closeItem(): void {
    this.itemDialog().nativeElement.close();
  }

  protected saveItem(): void {
    const farmId = this.farm.selected()?.id;
    if (!farmId) return;
    if (this.itemForm.invalid) return this.itemForm.markAllAsTouched();
    const v = this.itemForm.getRawValue();
    const body = { name: v.name.trim(), category: v.category, unit: v.unit.trim(), reorderLevel: v.reorderLevel };
    const editing = this.editing();
    this.saving.set(true);
    const call = editing ? this.api.updateStockItem(editing.id, body) : this.api.createStockItem({ ...body, farmId });
    call.subscribe({
      next: () => {
        this.saving.set(false);
        this.closeItem();
        this.load(farmId);
      },
      error: (e) => {
        this.formError.set(describeError(e));
        this.saving.set(false);
      },
    });
  }

  protected retire(item: StockItem): void {
    if (!confirm(this.i18n.t('Remove "{name}" from the stock list? Its history is kept.', { name: item.name }))) return;
    this.api.retireStockItem(item.id).subscribe({
      next: () => this.load(this.farm.selected()?.id),
      error: (e) => this.error.set(describeError(e)),
    });
  }

  protected saveMove(): void {
    if (this.moveForm.invalid) return this.moveForm.markAllAsTouched();
    const v = this.moveForm.getRawValue();
    if (v.kind !== 'Adjust' && (v.quantity ?? 0) <= 0) {
      this.formError.set('The quantity must be greater than zero.');
      return;
    }
    if (v.kind === 'Adjust' && !v.quantity) {
      this.formError.set('Enter how much to add or take off. Use a minus sign to take off.');
      return;
    }
    const item = this.chosen();
    const paidNow = v.kind === 'In' && v.totalCost && v.paidNow !== null && v.paidNow < v.totalCost ? v.paidNow : null;
    if (paidNow !== null && !v.supplier.trim()) {
      this.formError.set('Write who you bought it from, so we know who you owe.');
      return;
    }
    this.saving.set(true);
    this.formError.set(null);
    this.api
      .recordStock({
        id: this.moveId,
        itemId: v.itemId,
        date: v.date,
        kind: v.kind,
        quantity: v.quantity!,
        totalCost: v.kind === 'In' && v.totalCost ? v.totalCost : null,
        cycleId: v.kind === 'Use' && v.cycleId ? v.cycleId : null,
        note: v.note.trim() || null,
        supplier: v.kind === 'In' ? v.supplier.trim() || null : null,
        recordAsExpense: v.recordAsExpense,
        paidNow,
        accountId: v.kind === 'In' && v.totalCost && v.accountId ? v.accountId : null,
      })
      .subscribe({
        next: (result) => {
          this.saving.set(false);
          this.closeMove();
          this.notice.set(() =>
            this.i18n.t(isQueued(result) ? 'Saved on this phone: {qty} {unit} of {name}. It will be sent when you are online.' : 'Saved: {qty} {unit} of {name}.', {
              qty: plain(Math.abs(v.quantity!)), unit: this.i18n.t(item?.unit ?? ''), name: item?.name ?? '',
            }),
          );
          this.load(this.farm.selected()?.id);
        },
        error: (e) => {
          this.formError.set(describeError(e));
          this.saving.set(false);
        },
      });
  }

  protected kindLabel(k: StockMovementKind): string {
    return { In: 'Bought', Use: 'Used', Adjust: 'Correction' }[k];
  }

  protected exportCsv(): void {
    const farmId = this.farm.selected()?.id;
    if (!farmId) return;
    this.api.downloadCsv('stock', { farmId }).subscribe({
      next: ({ blob, filename }) => saveFile(blob, filename),
      error: (e) => this.error.set(describeError(e)),
    });
  }

  private load(farmId: string | undefined): void {
    if (!farmId) {
      this.items.set(null);
      return;
    }
    this.error.set(null);
    this.api.stockItems(farmId).subscribe({ next: (i) => this.items.set(i), error: (e) => this.error.set(describeError(e)) });
    this.api.stockHistory(farmId, undefined, 30).subscribe({ next: (h) => this.history.set(h) });
    this.api.cycles(farmId).subscribe({ next: (c) => this.cycles.set(c.filter((x) => x.status === 'Active')) });
    if (this.auth.canSeeFinance()) this.api.accounts(farmId).subscribe({ next: (a) => this.accounts.set(a) });
  }
}
