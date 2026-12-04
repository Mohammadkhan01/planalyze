import { Component, computed, effect, inject, input, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { describeError } from '../../core/api-error';
import { AuthService } from '../../core/auth.service';
import { isNative, serverUrl } from '../../core/native';
import { TPipe } from '../../core/t.pipe';

@Component({
  selector: 'app-auth-page',
  imports: [ReactiveFormsModule, RouterLink, TPipe],
  templateUrl: './auth-page.html',
  styleUrl: './auth-page.scss',
})
export class AuthPage {
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  readonly mode = input<'login' | 'register'>('login');
  protected readonly isRegister = computed(() => this.mode() === 'register');

  protected readonly server = signal(isNative() ? serverUrl() : null);
  protected readonly submitting = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly form = this.fb.group({
    displayName: [''],
    businessName: [''],
    email: ['', [Validators.required, Validators.email, Validators.maxLength(254)]],
    password: ['', [Validators.required, Validators.minLength(8), Validators.maxLength(128)]],
  });

  constructor() {
    effect(() => {
      const name = this.form.controls.displayName;
      name.setValidators(this.isRegister() ? [Validators.required, Validators.minLength(2), Validators.maxLength(100)] : []);
      name.updateValueAndValidity();

      const business = this.form.controls.businessName;
      business.setValidators(this.isRegister() ? [Validators.required, Validators.minLength(2), Validators.maxLength(120)] : []);
      business.updateValueAndValidity();
    });
  }

  protected submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const { displayName, businessName, email, password } = this.form.getRawValue();
    this.submitting.set(true);
    this.error.set(null);

    const request$ = this.isRegister()
      ? this.auth.register(email, displayName.trim(), password, businessName.trim())
      : this.auth.login(email, password);

    request$.subscribe({
      next: () => void this.router.navigate(['/']),
      error: (e: unknown) => {
        this.error.set(describeError(e));
        this.submitting.set(false);
      },
    });
  }

  protected showError(name: 'displayName' | 'businessName' | 'email' | 'password'): boolean {
    const c = this.form.controls[name];
    return c.invalid && (c.touched || c.dirty);
  }
}
