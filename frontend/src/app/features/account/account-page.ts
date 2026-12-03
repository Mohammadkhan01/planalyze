import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { describeError } from '../../core/api-error';
import { AuthService } from '../../core/auth.service';
import { FarmApi } from '../../core/farm-api.service';
import { niceDate } from '../../core/format';
import { I18n } from '../../core/i18n.service';
import { NotificationSettings } from '../../core/models';
import { AlertSettingsForm, AlertSettingsValue } from '../notifications/alert-settings-form';
import { TPipe } from '../../core/t.pipe';

@Component({
  selector: 'app-account-page',
  imports: [ReactiveFormsModule, TPipe, AlertSettingsForm],
  templateUrl: './account-page.html',
})
export class AccountPage {
  protected readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly api = inject(FarmApi);
  protected readonly i18n = inject(I18n);
  protected readonly niceDate = niceDate;

  protected readonly alerts = signal<NotificationSettings | null>(null);
  protected readonly alertBusy = signal(false);
  protected readonly alertError = signal<string | null>(null);
  protected readonly alertNotice = signal<string | null>(null);

  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly done = signal(false);

  protected readonly form = this.fb.group({
    current: ['', Validators.required],
    next: ['', [Validators.required, Validators.minLength(8), Validators.maxLength(128)]],
    again: ['', Validators.required],
  });

  constructor() {
    this.api.notificationSettings().subscribe({ next: (s) => this.alerts.set(s), error: (e) => this.alertError.set(describeError(e)) });
  }

  protected saveAlerts(value: AlertSettingsValue): void {
    this.alertBusy.set(true);
    this.alertError.set(null);
    this.alertNotice.set(null);
    this.api.saveNotificationSettings(value).subscribe({
      next: (s) => {
        this.alerts.set(s);
        this.alertBusy.set(false);
        this.alertNotice.set(this.i18n.t('Alert settings saved.'));
      },
      error: (e) => {
        this.alertError.set(describeError(e));
        this.alertBusy.set(false);
      },
    });
  }

  protected sendTest(): void {
    this.alertBusy.set(true);
    this.alertError.set(null);
    this.alertNotice.set(null);
    this.api.sendTestMessage().subscribe({
      next: (h) => {
        this.alertBusy.set(false);
        this.alertNotice.set(this.i18n.t(h.status === 'Sent' ? 'Test message sent.' : 'The test message was not sent.'));
        this.api.notificationSettings().subscribe({ next: (s) => this.alerts.set(s) });
      },
      error: (e) => {
        this.alertError.set(describeError(e));
        this.alertBusy.set(false);
      },
    });
  }

  protected submit(): void {
    this.done.set(false);
    if (this.form.invalid) return this.form.markAllAsTouched();
    const { current, next, again } = this.form.getRawValue();
    if (next !== again) {
      this.error.set('The two new passwords do not match.');
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    this.auth.changePassword(current, next).subscribe({
      next: () => {
        this.busy.set(false);
        this.form.reset();
        this.done.set(true);
        void this.router.navigate([this.auth.canSeeFinance() ? '/' : '/routine']);
      },
      error: (e) => {
        this.error.set(describeError(e));
        this.busy.set(false);
      },
    });
  }

  protected invalid(name: 'current' | 'next' | 'again'): boolean {
    const c = this.form.controls[name];
    return c.invalid && c.touched;
  }
}
