import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, tap } from 'rxjs';
import { AuthResponse, User } from './models';

export const SESSION_KEY = 'farmops.session';

interface StoredSession {
  token: string;
  expiresAtUtc: string;
  user: User;
}

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);

  private readonly session = signal<StoredSession | null>(this.restore());

  readonly user = computed(() => this.session()?.user ?? null);
  readonly token = computed(() => this.session()?.token ?? null);
  readonly isAuthenticated = computed(() => this.session() !== null);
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

  logout(redirect = true): void {
    this.session.set(null);
    localStorage.removeItem(SESSION_KEY);
    if (redirect) void this.router.navigate(['/login']);
  }

  private start(response: AuthResponse): void {
    const session: StoredSession = {
      token: response.accessToken,
      expiresAtUtc: response.expiresAtUtc,
      user: response.user,
    };
    this.session.set(session);
    localStorage.setItem(SESSION_KEY, JSON.stringify(session));
  }

  private restore(): StoredSession | null {
    try {
      const raw = localStorage.getItem(SESSION_KEY);
      if (!raw) return null;
      const session = JSON.parse(raw) as StoredSession;
      if (!session.token || new Date(session.expiresAtUtc).getTime() <= Date.now()) {
        localStorage.removeItem(SESSION_KEY);
        return null;
      }
      return session;
    } catch {
      localStorage.removeItem(SESSION_KEY);
      return null;
    }
  }
}
