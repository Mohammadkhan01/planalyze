import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, catchError, finalize, map, of, shareReplay, tap } from 'rxjs';
import { AuthResponse, User } from './models';

/**
 * Only a flag is kept in the browser. The access token lives in memory and the refresh token is an HttpOnly cookie
 * the page cannot read, so a script injected into the page cannot steal a long-lived session.
 */
export const SIGNED_IN_HINT = 'farmops.signedin';

interface Session {
  token: string;
  expiresAtUtc: string;
  user: User;
}

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);

  private readonly session = signal<Session | null>(null);
  private inflightRefresh: Observable<boolean> | null = null;

  readonly user = computed(() => this.session()?.user ?? null);
  readonly token = computed(() => this.session()?.token ?? null);
  readonly isAuthenticated = computed(() => this.session() !== null);
  readonly mustChangePassword = computed(() => this.user()?.mustChangePassword === true);
  readonly role = computed(() => this.user()?.role ?? null);
  readonly canSeeFinance = computed(() => this.role() === 'Owner' || this.role() === 'Manager');
  readonly canManageStructure = this.canSeeFinance;
  readonly isOwner = computed(() => this.role() === 'Owner');

  login(email: string, password: string): Observable<AuthResponse> {
    return this.http.post<AuthResponse>('/api/v1/auth/login', { email, password }).pipe(tap((r) => this.start(r)));
  }

  register(email: string, displayName: string, password: string, businessName: string): Observable<AuthResponse> {
    return this.http
      .post<AuthResponse>('/api/v1/auth/register', { email, displayName, password, businessName })
      .pipe(tap((r) => this.start(r)));
  }

  changePassword(currentPassword: string, newPassword: string): Observable<AuthResponse> {
    return this.http
      .post<AuthResponse>('/api/v1/auth/change-password', { currentPassword, newPassword })
      .pipe(tap((r) => this.start(r)));
  }

  /** Trades the refresh cookie for a new access token. One call is shared by every request that needs it at once. */
  refresh(): Observable<boolean> {
    if (!this.inflightRefresh) {
      this.inflightRefresh = this.http.post<AuthResponse>('/api/v1/auth/refresh', {}).pipe(
        tap((r) => this.start(r)),
        map(() => true),
        catchError(() => {
          this.clear();
          return of(false);
        }),
        finalize(() => (this.inflightRefresh = null)),
        shareReplay(1),
      );
    }
    return this.inflightRefresh;
  }

  /** Called once before the first page: signs the person straight back in if their cookie is still good. */
  restore(): Observable<boolean> {
    return this.hasHint() ? this.refresh() : of(false);
  }

  logout(redirect = true): void {
    if (this.session()) this.http.post('/api/v1/auth/logout', {}).pipe(catchError(() => of(null))).subscribe();
    this.clear();
    if (redirect) void this.router.navigate(['/login']);
  }

  private clear(): void {
    this.session.set(null);
    try {
      localStorage.removeItem(SIGNED_IN_HINT);
    } catch {
      /* storage can be unavailable in private mode */
    }
  }

  private start(response: AuthResponse): void {
    this.session.set({ token: response.accessToken, expiresAtUtc: response.expiresAtUtc, user: response.user });
    try {
      localStorage.setItem(SIGNED_IN_HINT, '1');
    } catch {
      /* the session still works until the page is closed */
    }
  }

  private hasHint(): boolean {
    try {
      return localStorage.getItem(SIGNED_IN_HINT) === '1';
    } catch {
      return false;
    }
  }
}
