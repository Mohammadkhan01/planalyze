import { Component, effect, inject, input, output } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { AlertChannel } from '../../core/models';
import { TPipe } from '../../core/t.pipe';

export interface AlertSettingsValue {
  phone: string | null;
  channel: AlertChannel;
  language: 'en' | 'bn';
}

/** Phone number, channel and language for the daily alert message. Used for yourself and, by an owner, for each team member. */
@Component({
  selector: 'app-alert-settings-form',
  imports: [ReactiveFormsModule, TPipe],
  template: `
    <form [formGroup]="form" (ngSubmit)="submit()" novalidate class="stack">
      <div class="form-grid">
        <div class="field">
          <label [for]="idPrefix() + '-channel'">{{ 'Send my alerts by' | t }}</label>
          <select [id]="idPrefix() + '-channel'" class="input" formControlName="channel">
            <option value="None">{{ 'Do not send' | t }}</option>
            <option value="Sms">{{ 'SMS' | t }}</option>
            <option value="WhatsApp">{{ 'WhatsApp' | t }}</option>
          </select>
        </div>
        <div class="field">
          <label [for]="idPrefix() + '-phone'">{{ 'Mobile number' | t }}</label>
          <input [id]="idPrefix() + '-phone'" type="tel" inputmode="tel" class="input" formControlName="phone" autocomplete="tel" placeholder="01XXXXXXXXX" />
          <span class="hint">{{ 'A Bangladesh number such as 01712345678, or a full number starting with +.' | t }}</span>
        </div>
        <div class="field">
          <label [for]="idPrefix() + '-lang'">{{ 'Message language' | t }}</label>
          <select [id]="idPrefix() + '-lang'" class="input" formControlName="language">
            <option value="en">English</option>
            <option value="bn">বাংলা</option>
          </select>
        </div>
      </div>
      <div class="row"><button type="submit" class="btn primary" [disabled]="busy()">{{ 'Save alert settings' | t }}</button></div>
    </form>
  `,
})
export class AlertSettingsForm {
  private readonly fb = inject(FormBuilder).nonNullable;

  readonly phone = input<string | null>(null);
  readonly channel = input<AlertChannel>('None');
  readonly language = input<'en' | 'bn'>('en');
  readonly busy = input(false);
  readonly idPrefix = input('as');
  readonly saved = output<AlertSettingsValue>();

  protected readonly form = this.fb.group({
    channel: ['None' as AlertChannel],
    phone: [''],
    language: ['en' as 'en' | 'bn'],
  });

  constructor() {
    effect(() => {
      this.form.reset({ channel: this.channel(), phone: this.phone() ?? '', language: this.language() });
    });
  }

  protected submit(): void {
    const v = this.form.getRawValue();
    this.saved.emit({ phone: v.phone.trim() || null, channel: v.channel, language: v.language });
  }
}
