import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, catchError, defer, finalize, from, map, of, shareReplay, switchMap, tap, throwError } from 'rxjs';
import { AuthResponse, User } from './models';
import { isNative, refreshTokenStore } from './native';
import { clearOfflineCopies } from './native-cache';
import { PasskeyService } from './passkey.service';

/**
 * Only a flag is kept in the browser. The access token lives in memory and the refresh token is an HttpOnly cookie
 * the page cannot read, so a script injected into the page cannot steal a long-lived session.
 */
export const SIGNED_IN_HINT = 'farmops.signedin';
const PROFILE_KEY = 'farmops.profile';
const LOGOUT_PENDING = 'farmops.logout.pending';

interface Session {
  token: string;
  expiresAtUtc: string;
  user: User;
}

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly passkeys = inject(PasskeyService);

  private readonly session = signal<Session | null>(null);
  private inflightRefresh: Observable<boolean> | null = null;

  readonly user = computed(() => this.session()?.user ?? null);
  readonly token = computed(() => this.session()?.token || null);
  /** True when the app was opened without a connection: the person is known, but no access token yet. */
  readonly offlineSession = computed(() => this.session() !== null && !this.session()!.token);
  readonly isAuthenticated = computed(() => this.session() !== null);
  readonly mustChangePassword = computed(() => this.user()?.mustChangePassword === true);
  readonly role = computed(() => this.user()?.role ?? null);
  readonly canSeeFinance = computed(() => this.role() === 'Owner' || this.role() === 'Manager');
  readonly canManageStructure = this.canSeeFinance;
  readonly isOwner = computed(() => this.role() === 'Owner');

  login(email: string, password: string): Observable<AuthResponse> {
    return this.http.post<AuthResponse>('/api/v1/auth/login', { email, password }).pipe(this.keepToken(), tap((r) => this.start(r)));
  }

  /** Signs in with the phone's face, fingerprint or screen lock. Resolves to null when the person closes the phone's prompt. */
  async loginWithPasskey(): Promise<AuthResponse | null> {
    const response = await this.passkeys.signIn();
    if (response) this.start(response);
    return response;
  }

  register(email: string, displayName: string, password: string, businessName: string): Observable<AuthResponse> {
    return this.http
      .post<AuthResponse>('/api/v1/auth/register', { email, displayName, password, businessName })
      .pipe(this.keepToken(), tap((r) => this.start(r)));
  }

  changePassword(currentPassword: string, newPassword: string): Observable<AuthResponse> {
    return this.http
      .post<AuthResponse>('/api/v1/auth/change-password', { currentPassword, newPassword })
      .pipe(this.keepToken(), tap((r) => this.start(r)));
  }

  /** Trades the refresh cookie for a new access token. One call is shared by every request that needs it at once. */
  refresh(): Observable<boolean> {
    if (!this.inflightRefresh) {
      this.inflightRefresh = this.refreshCall().pipe(
        this.keepToken(),
        tap((r) => this.start(r)),
        map(() => true),
        catchError((error: unknown) => {
          // No connection, a busy server or a rate limit says nothing about whether the sign-in is still good, so keep it
          // and try again later. Only an answer that refuses the cookie ends the session.
          const transient = error instanceof HttpErrorResponse && (error.status === 0 || error.status === 429 || error.status >= 500);
          if (!transient) {
            this.clear();
            void refreshTokenStore.clear();
          }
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
    this.finishPendingLogout();
    if (!this.hasHint()) return of(false);
    return this.refresh().pipe(
      map((ok) => {
        if (ok) return true;
        const cached = this.hasHint() ? this.cachedProfile() : null;
        if (!cached) return false;
        this.session.set({ token: '', expiresAtUtc: '', user: cached });
        return true;
      }),
    );
  }

  /** Signing out with no connection still has to end the server session, so it is finished once the phone is online. */
  finishPendingLogout(): void {
    if (!this.flag(LOGOUT_PENDING)) return;
    this.logoutCall().subscribe({
      next: () => this.setFlag(LOGOUT_PENDING, false),
      error: (e: unknown) => {
        if (!(e instanceof HttpErrorResponse && e.status === 0)) this.setFlag(LOGOUT_PENDING, false);
      },
    });
  }

  logout(redirect = true): void {
    if (this.session() && !this.offlineSession()) {
      this.logoutCall().subscribe({
        error: (e: unknown) => {
          if (e instanceof HttpErrorResponse && e.status === 0) this.setFlag(LOGOUT_PENDING, true);
        },
      });
    } else if (this.offlineSession()) {
      this.setFlag(LOGOUT_PENDING, true);
    }
    this.clear();
    if (redirect) void this.router.navigate(['/login']);
  }

  /** The app sends its refresh token in the body and keeps it in secure storage; a browser sends its cookie automatically. */
  private refreshCall(): Observable<AuthResponse> {
    if (!isNative()) return this.http.post<AuthResponse>('/api/v1/auth/refresh', {});
    return defer(() => from(refreshTokenStore.get())).pipe(
      switchMap((token) =>
        token
          ? this.http.post<AuthResponse>('/api/v1/auth/refresh', { refreshToken: token })
          : throwError(() => new HttpErrorResponse({ status: 401, url: '/api/v1/auth/refresh' })),
      ),
    );
  }

  private logoutCall(): Observable<unknown> {
    if (!isNative()) return this.http.post('/api/v1/auth/logout', {});
    return defer(() => from(refreshTokenStore.get())).pipe(
      switchMap((token) => this.http.post('/api/v1/auth/logout', { refreshToken: token })),
      switchMap((result) => from(refreshTokenStore.clear()).pipe(map(() => result))),
    );
  }

  /**
   * Stores a new refresh token before anything else can use the old one, which the server has already retired.
   * Does nothing in a browser, where the cookie is set by the server.
   */
  private keepToken() {
    return switchMap((response: AuthResponse) =>
      response.refreshToken && isNative() ? from(refreshTokenStore.set(response.refreshToken)).pipe(map(() => response)) : of(response),
    );
  }

  private clear(): void {
    this.session.set(null);
    try {
      localStorage.removeItem(SIGNED_IN_HINT);
      localStorage.removeItem(PROFILE_KEY);
    } catch {
      /* storage can be unavailable in private mode */
    }
    void clearCachedData();
    clearOfflineCopies();
  }

  private start(response: AuthResponse): void {
    this.session.set({ token: response.accessToken, expiresAtUtc: response.expiresAtUtc, user: response.user });
    try {
      localStorage.setItem(SIGNED_IN_HINT, '1');
      localStorage.setItem(PROFILE_KEY, JSON.stringify(response.user));
    } catch {
      /* the session still works until the page is closed */
    }
  }

  private cachedProfile(): User | null {
    try {
      const parsed: unknown = JSON.parse(localStorage.getItem(PROFILE_KEY) ?? 'null');
      return parsed && typeof parsed === 'object' && typeof (parsed as User).id === 'string' ? (parsed as User) : null;
    } catch {
      return null;
    }
  }

  private flag(key: string): boolean {
    try {
      return localStorage.getItem(key) === '1';
    } catch {
      return false;
    }
  }

  private setFlag(key: string, on: boolean): void {
    try {
      if (on) localStorage.setItem(key, '1');
      else localStorage.removeItem(key);
    } catch {
      /* nothing to do */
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

/** The offline copy of server answers belongs to whoever was signed in, so it goes when they sign out. */
async function clearCachedData(): Promise<void> {
  if (typeof caches === 'undefined') return;
  try {
    const names = await caches.keys();
    await Promise.all(names.filter((n) => n.includes(':data:')).map((n) => caches.delete(n)));
  } catch {
    /* the cache API can be unavailable */
  }
}
