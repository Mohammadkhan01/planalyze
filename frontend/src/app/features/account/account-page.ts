import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { describeError } from '../../core/api-error';
import { AuthService } from '../../core/auth.service';
import { TPipe } from '../../core/t.pipe';

@Component({
  selector: 'app-account-page',
  imports: [ReactiveFormsModule, TPipe],
  templateUrl: './account-page.html',
})
export class AccountPage {
  protected readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly done = signal(false);

  protected readonly form = this.fb.group({
    current: ['', Validators.required],
    next: ['', [Validators.required, Validators.minLength(8), Validators.maxLength(128)]],
    again: ['', Validators.required],
  });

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
