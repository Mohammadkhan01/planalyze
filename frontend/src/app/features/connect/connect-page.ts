import { HttpClient } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { normaliseServerUrl, saveServerUrl, serverUrl } from '../../core/native';
import { TPipe } from '../../core/t.pipe';
import { LanguageSwitch } from '../../core/language-switch';

/** First screen of the phone app: which farm server to talk to. A browser never needs it. */
@Component({
  selector: 'app-connect-page',
  imports: [ReactiveFormsModule, TPipe, LanguageSwitch],
  template: `
    <section class="card panel connect">
      <div class="lang"><app-language-switch /></div>
      <h1>{{ 'Connect to your farm' | t }}</h1>
      <p class="muted">{{ 'Enter the web address of your FarmOps server. Your farm owner or whoever set up the server can tell you.' | t }}</p>
      <form [formGroup]="form" (ngSubmit)="connect()" novalidate class="stack">
        @if (error(); as message) { <div class="alert error" role="alert">{{ message | t }}</div> }
        <div class="field">
          <label for="server">{{ 'Server address' | t }}</label>
          <input id="server" class="input" formControlName="address" inputmode="url" autocapitalize="off" autocorrect="off" spellcheck="false"
                 placeholder="farm.example.com" [class.invalid]="form.controls.address.touched && form.controls.address.invalid" />
          <span class="hint">{{ 'For example farm.example.com. Use https unless you are testing on your own network.' | t }}</span>
        </div>
        <div class="row">
          <button type="submit" class="btn primary" [disabled]="checking()">{{ (checking() ? 'Checking...' : 'Connect') | t }}</button>
          @if (current()) { <button type="button" class="btn" (click)="cancel()">{{ 'Cancel' | t }}</button> }
        </div>
      </form>
    </section>
  `,
  styles: `
    .connect { max-width: 28rem; margin: 8vh auto 0; display: grid; gap: 12px; }
    .connect h1 { margin: 0; font-size: 22px; }
    .lang { justify-self: end; }
  `,
})
export class ConnectPage {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly current = signal(serverUrl());
  protected readonly checking = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly form = this.fb.group({ address: [serverUrl() ?? '', Validators.required] });

  protected connect(): void {
    const address = normaliseServerUrl(this.form.controls.address.value);
    if (!address) {
      this.form.controls.address.markAsTouched();
      this.error.set('That does not look like a web address. Try something like farm.example.com.');
      return;
    }
    this.checking.set(true);
    this.error.set(null);
    this.http.get(`${address}/health/live`, { responseType: 'text' }).subscribe({
      next: () => {
        saveServerUrl(address);
        this.checking.set(false);
        void this.router.navigate(['/login']);
      },
      error: () => {
        this.checking.set(false);
        this.error.set('Cannot reach that server. Check the address and your connection, then try again.');
      },
    });
  }

  protected cancel(): void {
    void this.router.navigate(['/login']);
  }
}
