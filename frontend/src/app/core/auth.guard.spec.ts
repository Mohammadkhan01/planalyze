import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideRouter, Router, UrlTree } from '@angular/router';
import { signal } from '@angular/core';
import { AuthService } from './auth.service';
import { authGuard, financeGuard, guestGuard } from './auth.guard';

function run(guard: typeof authGuard, authenticated: boolean, finance = true) {
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      provideHttpClient(),
      { provide: AuthService, useValue: { isAuthenticated: signal(authenticated), canSeeFinance: signal(finance) } },
    ],
  });
  return TestBed.runInInjectionContext(() => guard({} as never, {} as never));
}

describe('route guards', () => {
  it('authGuard redirects anonymous users to /login', () => {
    const result = run(authGuard, false) as UrlTree;
    expect(TestBed.inject(Router).serializeUrl(result)).toBe('/login');
  });

  it('authGuard lets authenticated users through', () => {
    expect(run(authGuard, true)).toBe(true);
  });

  it('guestGuard redirects authenticated users home', () => {
    const result = run(guestGuard, true) as UrlTree;
    expect(TestBed.inject(Router).serializeUrl(result)).toBe('/');
  });

  it('guestGuard allows anonymous users', () => {
    expect(run(guestGuard, false)).toBe(true);
  });

  it('financeGuard sends workers to the activities page', () => {
    const result = run(financeGuard, true, false) as UrlTree;
    expect(TestBed.inject(Router).serializeUrl(result)).toBe('/activity');
  });

  it('financeGuard lets owners and managers through', () => {
    expect(run(financeGuard, true, true)).toBe(true);
  });
});
