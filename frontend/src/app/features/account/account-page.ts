import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { describeError } from '../../core/api-error';
import { AuthService } from '../../core/auth.service';
import { FarmApi } from '../../core/farm-api.service';
import { niceDate, toIso } from '../../core/format';
import { I18n } from '../../core/i18n.service';
import { NotificationSettings } from '../../core/models';
import { isNative } from '../../core/native';
import { passkeysSupported, wasCancelled } from '../../core/passkey';
import { PasskeyDevice, PasskeyService } from '../../core/passkey.service';
import { FACE_TIP_KEY } from '../../core/face-tip';
import { AlertSettingsForm, AlertSettingsValue } from '../notifications/alert-settings-form';
import { TPipe } from '../../core/t.pipe';

@Component({
  selector: 'app-account-page',
  imports: [ReactiveFormsModule, TPipe, AlertSettingsForm],
  templateUrl: './account-page.html',
  styles: `
    .devices { list-style: none; margin: 0 0 12px; padding: 0; display: grid; gap: 8px; }
    .devices li { display: flex; justify-content: space-between; align-items: center; gap: 12px; padding: 10px 12px; border: 1px solid var(--border); border-radius: 10px; }
    .devices li div { display: grid; gap: 2px; }
  `,
})
export class AccountPage {
  protected readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly api = inject(FarmApi);
  private readonly passkeys = inject(PasskeyService);
  protected readonly i18n = inject(I18n);
  protected readonly niceDate = niceDate;
  protected readonly dayOf = (utc: string): string => toIso(new Date(utc));

  protected readonly alerts = signal<NotificationSettings | null>(null);
  protected readonly alertBusy = signal(false);
  protected readonly alertError = signal<string | null>(null);
  protected readonly alertNotice = signal<string | null>(null);

  /** Why face sign-in cannot be used here, or null when it can. */
  protected readonly faceUnavailable = signal<string | null>(
    isNative() ? 'Face and fingerprint sign-in is not in the phone app yet. Open FarmOps in your phone browser to set it up.'
      : passkeysSupported() ? null : 'This browser cannot use face or fingerprint sign-in.',
  );
  protected readonly devices = signal<PasskeyDevice[]>([]);
  protected readonly faceBusy = signal(false);
  protected readonly faceError = signal<string | null>(null);
  protected readonly faceNotice = signal<string | null>(null);

  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly done = signal(false);

  protected readonly form = this.fb.group({
    current: ['', Validators.required],
    next: ['', [Validators.required, Validators.minLength(8), Validators.maxLength(128)]],
    again: ['', Validators.required],
  });

  constructor() {
    if (this.faceUnavailable() === null) {
      this.passkeys.enabled().subscribe({
        next: (on) => {
          if (!on) this.faceUnavailable.set('Face and fingerprint sign-in is not switched on for this server. Ask whoever runs the server.');
          else this.loadDevices();
        },
        error: (e) => this.faceError.set(describeError(e)),
      });
    }
    this.api.notificationSettings().subscribe({ next: (s) => this.alerts.set(s), error: (e) => this.alertError.set(describeError(e)) });
  }

  private loadDevices(): void {
    this.passkeys.list().subscribe({ next: (d) => this.devices.set(d), error: (e) => this.faceError.set(describeError(e)) });
  }

  protected async setUpFace(): Promise<void> {
    this.faceBusy.set(true);
    this.faceError.set(null);
    this.faceNotice.set(null);
    try {
      if (await this.passkeys.register()) {
        this.faceNotice.set(this.i18n.t('This device can now sign you in with your face or fingerprint.'));
        try {
          localStorage.setItem(`${FACE_TIP_KEY}.${this.auth.user()?.id}`, 'done');
        } catch {
          /* the reminder may show again */
        }
        this.loadDevices();
      }
    } catch (e) {
      this.faceError.set(wasCancelled(e) ? 'Setup was cancelled. Nothing was changed.' : describeError(e));
    } finally {
      this.faceBusy.set(false);
    }
  }

  protected removeDevice(device: PasskeyDevice): void {
    if (!confirm(this.i18n.t('Stop signing in on {device} with a face or fingerprint?', { device: device.label }))) return;
    this.faceError.set(null);
    this.faceNotice.set(null);
    this.passkeys.remove(device.id).subscribe({
      next: () => {
        this.faceNotice.set(this.i18n.t('Removed.'));
        this.loadDevices();
      },
      error: (e) => this.faceError.set(describeError(e)),
    });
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
