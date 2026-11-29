import { Component, ElementRef, computed, effect, inject, signal, untracked, viewChild } from '@angular/core';
import { describeError } from '../../core/api-error';
import { FarmApi } from '../../core/farm-api.service';
import { FarmContext } from '../../core/farm-context.service';
import { digits, niceDate, plain, taka } from '../../core/format';
import { I18n } from '../../core/i18n.service';
import { BuyerBalance, BuyerStatement, StatementLine } from '../../core/models';
import { TPipe } from '../../core/t.pipe';
import { PaymentDialog, PaymentSaved } from './payment-dialog';

@Component({
  selector: 'app-buyers-page',
  imports: [TPipe, PaymentDialog],
  templateUrl: './buyers-page.html',
  styleUrl: './buyers-page.scss',
})
export class BuyersPage {
  private readonly api = inject(FarmApi);
  protected readonly farm = inject(FarmContext);
  protected readonly i18n = inject(I18n);

  protected readonly taka = taka;
  protected readonly plain = plain;
  protected readonly niceDate = niceDate;

  protected readonly rows = signal<BuyerBalance[] | null>(null);
  protected readonly statement = signal<BuyerStatement | 'loading' | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly notice = signal<(() => string) | null>(null);

  private readonly payment = viewChild.required(PaymentDialog);
  private readonly statementDialog = viewChild.required<ElementRef<HTMLDialogElement>>('statementDialog');

  protected readonly totalDue = computed(() => (this.rows() ?? []).reduce((sum, r) => sum + r.due, 0));
  protected readonly names = computed(() => (this.rows() ?? []).map((r) => r.name));

  constructor() {
    effect(() => {
      const id = this.farm.selected()?.id;
      untracked(() => this.load(id));
    });
  }

  protected pay(buyer = ''): void {
    this.payment().open(buyer);
  }

  protected onSaved(p: PaymentSaved): void {
    this.notice.set(() => this.i18n.t('Payment of {amount} from {buyer} recorded.', { amount: taka(p.amount), buyer: p.buyer }));
    this.load(this.farm.selected()?.id);
  }

  protected openStatement(row: BuyerBalance): void {
    const farmId = this.farm.selected()?.id;
    if (!farmId) return;
    this.statement.set('loading');
    this.statementDialog().nativeElement.showModal();
    this.api.buyerStatement(farmId, row.name).subscribe({
      next: (s) => this.statement.set(s),
      error: (e) => {
        this.statementDialog().nativeElement.close();
        this.error.set(describeError(e));
      },
    });
  }

  /** The backend sends "Milk 24 liter × 70" or a payment note; show it in the chosen language. */
  protected describe(line: StatementLine): string {
    if (line.kind === 'Payment') return line.description ? this.i18n.t(line.description) : this.i18n.t('Payment');
    const match = /^(.+) ([\d.]+) (\S+) × ([\d.]+)$/.exec(line.description);
    if (!match) return line.description;
    const [, product, qty, unit, rate] = match;
    return `${this.i18n.t(product)} ${digits(qty)} ${this.i18n.t(unit)} × ${digits(rate)}`;
  }

  protected loadedStatement(): BuyerStatement | null {
    const s = this.statement();
    return s && s !== 'loading' ? s : null;
  }

  private load(farmId: string | undefined): void {
    if (!farmId) {
      this.rows.set(null);
      return;
    }
    this.error.set(null);
    this.api.buyers(farmId).subscribe({
      next: (r) => this.rows.set(r),
      error: (e) => this.error.set(describeError(e)),
    });
  }
}
