import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AuthService } from './auth.service';
import { authInterceptor } from './auth.interceptor';
import { AuthResponse } from './models';
import { HttpClient } from '@angular/common/http';

const response = (expiresInMs = 3_600_000): AuthResponse => ({
  accessToken: 'tok',
  expiresAtUtc: new Date(Date.now() + expiresInMs).toISOString(),
  user: { id: '1', email: 'a@b.co', displayName: 'Ada', role: 'Owner', tenantId: 't1', tenantName: 'Green Valley' },
});

function setup() {
  TestBed.configureTestingModule({
    providers: [provideRouter([{ path: 'login', children: [] }]), provideHttpClient(withInterceptors([authInterceptor])), provideHttpClientTesting()],
  });
  return {
    auth: TestBed.inject(AuthService),
    http: TestBed.inject(HttpClient),
    ctrl: TestBed.inject(HttpTestingController),
  };
}

describe('AuthService', () => {
  beforeEach(() => localStorage.clear());

  it('stores the session after login and clears it on logout', () => {
    const { auth, ctrl } = setup();
    auth.login('a@b.co', 'password1').subscribe();
    ctrl.expectOne('/api/v1/auth/login').flush(response());

    expect(auth.isAuthenticated()).toBe(true);
    expect(auth.user()?.displayName).toBe('Ada');
    expect(localStorage.getItem('farmops.session')).toContain('tok');

    auth.logout(false);
    expect(auth.isAuthenticated()).toBe(false);
    expect(localStorage.getItem('farmops.session')).toBeNull();
  });

  it('derives what each role may see', () => {
    const { auth, ctrl } = setup();
    auth.login('a@b.co', 'password1').subscribe();
    ctrl.expectOne('/api/v1/auth/login').flush({ ...response(), user: { ...response().user, role: 'Worker' } });
    expect(auth.canSeeFinance()).toBe(false);
    expect(auth.isOwner()).toBe(false);

    auth.logout(false);
    auth.login('a@b.co', 'password1').subscribe();
    ctrl.expectOne('/api/v1/auth/login').flush(response());
    expect(auth.canSeeFinance()).toBe(true);
    expect(auth.isOwner()).toBe(true);
  });

  it('ignores an expired stored session', () => {
    localStorage.setItem(
      'farmops.session',
      JSON.stringify({ token: 'old', expiresAtUtc: new Date(Date.now() - 1000).toISOString(), user: {} }),
    );
    const { auth } = setup();
    expect(auth.isAuthenticated()).toBe(false);
  });

  it('ignores corrupted storage', () => {
    localStorage.setItem('farmops.session', '{not json');
    const { auth } = setup();
    expect(auth.isAuthenticated()).toBe(false);
  });
});

describe('authInterceptor', () => {
  beforeEach(() => localStorage.clear());

  it('attaches the bearer token to API calls only', () => {
    const { auth, http, ctrl } = setup();
    auth.login('a@b.co', 'password1').subscribe();
    ctrl.expectOne('/api/v1/auth/login').flush(response());

    http.get('/api/v1/farms').subscribe();
    expect(ctrl.expectOne('/api/v1/farms').request.headers.get('Authorization')).toBe('Bearer tok');

    http.get('https://other.example.com/data').subscribe();
    expect(ctrl.expectOne('https://other.example.com/data').request.headers.has('Authorization')).toBe(false);
  });

  it('signs the user out on a 401 from a protected endpoint', () => {
    const { auth, http, ctrl } = setup();
    auth.login('a@b.co', 'password1').subscribe();
    ctrl.expectOne('/api/v1/auth/login').flush(response());

    http.get('/api/v1/farms').subscribe({ error: () => undefined });
    ctrl.expectOne('/api/v1/farms').flush({}, { status: 401, statusText: 'Unauthorized' });

    expect(auth.isAuthenticated()).toBe(false);
  });

  it('does not sign out when login itself fails', () => {
    const { auth, ctrl } = setup();
    auth.login('a@b.co', 'bad').subscribe({ error: () => undefined });
    ctrl.expectOne('/api/v1/auth/login').flush({}, { status: 401, statusText: 'Unauthorized' });
    expect(auth.isAuthenticated()).toBe(false);
  });
});
