import { Component, ElementRef, computed, effect, inject, signal, untracked, viewChild } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { describeError } from '../../core/api-error';
import { saveFile } from '../../core/download';
import { FarmApi } from '../../core/farm-api.service';
import { FarmContext } from '../../core/farm-context.service';
import { newId, niceDate, plain, taka, today } from '../../core/format';
import { I18n } from '../../core/i18n.service';
import { AttendanceRow, AttendanceStatus, Employee, WagePaymentKind, WageStatement, isQueued } from '../../core/models';
import { OfflineQueue } from '../../core/offline-queue.service';
import { TPipe } from '../../core/t.pipe';

@Component({
  selector: 'app-wages-page',
  imports: [ReactiveFormsModule, TPipe],
  templateUrl: './wages-page.html',
  styleUrl: './wages-page.scss',
})
export class WagesPage {
  private readonly api = inject(FarmApi);
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly queue = inject(OfflineQueue);
  protected readonly farm = inject(FarmContext);
  protected readonly i18n = inject(I18n);

  protected readonly plain = plain;
  protected readonly taka = taka;
  protected readonly niceDate = niceDate;
  protected readonly today = today;
  protected readonly statuses: { value: AttendanceStatus; label: string }[] = [
    { value: 'Present', label: 'Present' },
    { value: 'HalfDay', label: 'Half day' },
    { value: 'Absent', label: 'Absent' },
  ];

  protected readonly employees = signal<Employee[] | null>(null);
  protected readonly sheet = signal<AttendanceRow[]>([]);
  protected readonly date = signal(today());
  protected readonly statement = signal<WageStatement | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly formError = signal<string | null>(null);
  protected readonly notice = signal<(() => string) | null>(null);
  protected readonly saving = signal(false);
  protected readonly editing = signal<Employee | null>(null);
  protected readonly paying = signal<Employee | null>(null);

  private readonly employeeDialog = viewChild.required<ElementRef<HTMLDialogElement>>('employeeDialog');
  private readonly payDialog = viewChild.required<ElementRef<HTMLDialogElement>>('payDialog');
  private readonly statementDialog = viewChild.required<ElementRef<HTMLDialogElement>>('statementDialog');
  private payId = newId();

  protected readonly totalOwed = computed(() => (this.employees() ?? []).reduce((n, e) => n + Math.max(0, e.balance), 0));
  protected readonly monthEarned = computed(() => (this.employees() ?? []).reduce((n, e) => n + e.earnedThisMonth, 0));

  protected readonly employeeForm = this.fb.group({
    name: ['', Validators.required],
    phone: [''],
    dailyWage: [null as number | null, [Validators.required, Validators.min(0)]],
  });

  protected readonly payForm = this.fb.group({
    amount: [null as number | null, [Validators.required, Validators.min(0.01)]],
    kind: ['Salary' as WagePaymentKind],
    date: [today(), Validators.required],
    note: [''],
    recordAsExpense: [true],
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
  }

  protected statusOf(row: AttendanceRow): AttendanceStatus | null {
    return row.status;
  }

  protected mark(row: AttendanceRow, status: AttendanceStatus): void {
    this.api.setAttendance(row.employeeId, this.date(), status).subscribe({
      next: (result) => {
        this.sheet.update((rows) => rows.map((r) => (r.employeeId === row.employeeId ? { ...r, status } : r)));
        if (isQueued(result)) {
          this.notice.set(() => this.i18n.t('Saved on this phone: attendance for {name}. It will be sent when you are online.', { name: row.name }));
        } else {
          this.reloadEmployees();
        }
      },
      error: (e) => this.error.set(describeError(e)),
    });
  }

  protected changeDate(value: string): void {
    if (!value) return;
    this.date.set(value);
    const farmId = this.farm.selected()?.id;
    if (farmId) this.api.attendance(farmId, value).subscribe({ next: (s) => this.sheet.set(s), error: (e) => this.error.set(describeError(e)) });
  }

  protected openEmployee(e: Employee | null): void {
    this.editing.set(e);
    this.formError.set(null);
    this.employeeForm.reset(e ? { name: e.name, phone: e.phone ?? '', dailyWage: e.dailyWage } : { name: '', phone: '', dailyWage: null });
    this.employeeDialog().nativeElement.showModal();
  }

  protected closeEmployee(): void {
    this.employeeDialog().nativeElement.close();
  }

  protected saveEmployee(): void {
    const farmId = this.farm.selected()?.id;
    if (!farmId) return;
    if (this.employeeForm.invalid) return this.employeeForm.markAllAsTouched();
    const v = this.employeeForm.getRawValue();
    const body = { name: v.name.trim(), phone: v.phone.trim() || null, dailyWage: v.dailyWage! };
    const editing = this.editing();
    this.saving.set(true);
    const call = editing ? this.api.updateEmployee(editing.id, body) : this.api.addEmployee({ ...body, id: newId(), farmId });
    call.subscribe({
      next: () => {
        this.saving.set(false);
        this.closeEmployee();
        this.load(farmId);
      },
      error: (e) => {
        this.formError.set(describeError(e));
        this.saving.set(false);
      },
    });
  }

  protected retire(e: Employee): void {
    if (!confirm(this.i18n.t('Remove {name} from the list? Past attendance and payments are kept.', { name: e.name }))) return;
    this.api.retireEmployee(e.id).subscribe({
      next: () => this.load(this.farm.selected()?.id),
      error: (err) => this.error.set(describeError(err)),
    });
  }

  protected openPay(e: Employee): void {
    this.paying.set(e);
    this.payId = newId();
    this.formError.set(null);
    this.payForm.reset({ amount: e.balance > 0 ? e.balance : null, kind: 'Salary', date: today(), note: '', recordAsExpense: true });
    this.payDialog().nativeElement.showModal();
  }

  protected closePay(): void {
    this.payDialog().nativeElement.close();
  }

  protected savePay(): void {
    const e = this.paying();
    if (!e) return;
    if (this.payForm.invalid) return this.payForm.markAllAsTouched();
    const v = this.payForm.getRawValue();
    this.saving.set(true);
    this.formError.set(null);
    this.api.payWages({ id: this.payId, employeeId: e.id, date: v.date, amount: v.amount!, kind: v.kind, note: v.note.trim() || null, recordAsExpense: v.recordAsExpense }).subscribe({
      next: () => {
        this.saving.set(false);
        this.closePay();
        this.notice.set(() => this.i18n.t('Paid {amount} to {name}.', { amount: taka(v.amount), name: e.name }));
        this.load(this.farm.selected()?.id);
      },
      error: (err) => {
        this.formError.set(describeError(err));
        this.saving.set(false);
      },
    });
  }

  protected openStatement(e: Employee): void {
    this.statement.set(null);
    this.statementDialog().nativeElement.showModal();
    this.api.wageStatement(e.id).subscribe({
      next: (s) => this.statement.set(s),
      error: (err) => {
        this.statementDialog().nativeElement.close();
        this.error.set(describeError(err));
      },
    });
  }

  protected closeStatement(): void {
    this.statementDialog().nativeElement.close();
  }

  protected describe(kind: string, description: string): string {
    if (kind === 'Work') return this.i18n.t(description);
    return description ? this.i18n.t(description) : this.i18n.t(kind);
  }

  protected exportCsv(): void {
    const farmId = this.farm.selected()?.id;
    if (!farmId) return;
    this.api.downloadCsv('wages', { farmId }).subscribe({
      next: ({ blob, filename }) => saveFile(blob, filename),
      error: (e) => this.error.set(describeError(e)),
    });
  }

  private reloadEmployees(): void {
    const farmId = this.farm.selected()?.id;
    if (farmId) this.api.employees(farmId).subscribe({ next: (e) => this.employees.set(e) });
  }

  private load(farmId: string | undefined): void {
    if (!farmId) {
      this.employees.set(null);
      return;
    }
    this.error.set(null);
    this.api.employees(farmId).subscribe({ next: (e) => this.employees.set(e), error: (e) => this.error.set(describeError(e)) });
    this.api.attendance(farmId, this.date()).subscribe({ next: (s) => this.sheet.set(s) });
  }
}
