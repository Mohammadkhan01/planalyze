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

  it('keeps the token in memory only and clears the sign-in flag on logout', () => {
    const { auth, ctrl } = setup();
    auth.login('a@b.co', 'password1').subscribe();
    ctrl.expectOne('/api/v1/auth/login').flush(response());

    expect(auth.isAuthenticated()).toBe(true);
    expect(auth.user()?.displayName).toBe('Ada');
    expect(localStorage.getItem('farmops.signedin')).toBe('1');
    expect(JSON.stringify({ ...localStorage })).not.toContain('tok');

    auth.logout(false);
    ctrl.expectOne('/api/v1/auth/logout').flush(null);
    expect(auth.isAuthenticated()).toBe(false);
    expect(localStorage.getItem('farmops.signedin')).toBeNull();
  });

  it('derives what each role may see', () => {
    const { auth, ctrl } = setup();
    auth.login('a@b.co', 'password1').subscribe();
    ctrl.expectOne('/api/v1/auth/login').flush({ ...response(), user: { ...response().user, role: 'Worker' } });
    expect(auth.canSeeFinance()).toBe(false);
    expect(auth.isOwner()).toBe(false);

    auth.logout(false);
    ctrl.expectOne('/api/v1/auth/logout').flush(null);
    auth.login('a@b.co', 'password1').subscribe();
    ctrl.expectOne('/api/v1/auth/login').flush(response());
    expect(auth.canSeeFinance()).toBe(true);
    expect(auth.isOwner()).toBe(true);
  });

  it('does not call the server on start when nobody was signed in', () => {
    const { auth, ctrl } = setup();
    let result: boolean | undefined;
    auth.restore().subscribe((ok) => (result = ok));
    ctrl.expectNone('/api/v1/auth/refresh');
    expect(result).toBe(false);
  });

  it('signs back in from the refresh cookie on start', () => {
    localStorage.setItem('farmops.signedin', '1');
    const { auth, ctrl } = setup();
    let result: boolean | undefined;
    auth.restore().subscribe((ok) => (result = ok));
    ctrl.expectOne('/api/v1/auth/refresh').flush(response());
    expect(result).toBe(true);
    expect(auth.isAuthenticated()).toBe(true);
  });

  it('stays signed out when the refresh cookie is no longer valid', () => {
    localStorage.setItem('farmops.signedin', '1');
    const { auth, ctrl } = setup();
    let result: boolean | undefined;
    auth.restore().subscribe((ok) => (result = ok));
    ctrl.expectOne('/api/v1/auth/refresh').flush({}, { status: 401, statusText: 'Unauthorized' });
    expect(result).toBe(false);
    expect(auth.isAuthenticated()).toBe(false);
    expect(localStorage.getItem('farmops.signedin')).toBeNull();
  });

  it('knows when a temporary password must be replaced', () => {
    const { auth, ctrl } = setup();
    auth.login('a@b.co', 'password1').subscribe();
    ctrl.expectOne('/api/v1/auth/login').flush({ ...response(), user: { ...response().user, mustChangePassword: true } });
    expect(auth.mustChangePassword()).toBe(true);
  });
});

describe('AuthService offline', () => {
  beforeEach(() => localStorage.clear());

  const offline = { status: 0, statusText: 'Unknown Error' };

  it('keeps the person working from the saved profile when the phone has no connection', () => {
    localStorage.setItem('farmops.signedin', '1');
    localStorage.setItem('farmops.profile', JSON.stringify(response().user));
    const { auth, ctrl } = setup();
    let result: boolean | undefined;
    auth.restore().subscribe((ok) => (result = ok));
    ctrl.expectOne('/api/v1/auth/refresh').error(new ProgressEvent('error'), offline);

    expect(result).toBe(true);
    expect(auth.isAuthenticated()).toBe(true);
    expect(auth.offlineSession()).toBe(true);
    expect(localStorage.getItem('farmops.signedin')).toBe('1');
  });

  it.each([429, 503])('keeps the person signed in when the refresh answers %i', (status) => {
    localStorage.setItem('farmops.signedin', '1');
    localStorage.setItem('farmops.profile', JSON.stringify(response().user));
    const { auth, ctrl } = setup();
    let result: boolean | undefined;
    auth.restore().subscribe((ok) => (result = ok));
    ctrl.expectOne('/api/v1/auth/refresh').flush({}, { status, statusText: 'Busy' });
    expect(result).toBe(true);
    expect(auth.offlineSession()).toBe(true);
    expect(localStorage.getItem('farmops.signedin')).toBe('1');
  });

  it('signs out when there is no connection and nothing saved to continue with', () => {
    localStorage.setItem('farmops.signedin', '1');
    const { auth, ctrl } = setup();
    let result: boolean | undefined;
    auth.restore().subscribe((ok) => (result = ok));
    ctrl.expectOne('/api/v1/auth/refresh').error(new ProgressEvent('error'), offline);
    expect(result).toBe(false);
    expect(auth.isAuthenticated()).toBe(false);
  });

  it('does not keep the saved profile when the server says the sign-in is no longer valid', () => {
    localStorage.setItem('farmops.signedin', '1');
    localStorage.setItem('farmops.profile', JSON.stringify(response().user));
    const { auth, ctrl } = setup();
    auth.restore().subscribe();
    ctrl.expectOne('/api/v1/auth/refresh').flush({}, { status: 401, statusText: 'Unauthorized' });
    expect(auth.isAuthenticated()).toBe(false);
    expect(localStorage.getItem('farmops.profile')).toBeNull();
  });

  it('ends the server session later when signing out without a connection', () => {
    const { auth, ctrl } = setup();
    auth.login('a@b.co', 'password1').subscribe();
    ctrl.expectOne('/api/v1/auth/login').flush(response());

    auth.logout(false);
    ctrl.expectOne('/api/v1/auth/logout').error(new ProgressEvent('error'), offline);
    expect(auth.isAuthenticated()).toBe(false);
    expect(localStorage.getItem('farmops.logout.pending')).toBe('1');

    auth.finishPendingLogout();
    ctrl.expectOne('/api/v1/auth/logout').flush(null);
    expect(localStorage.getItem('farmops.logout.pending')).toBeNull();
  });
});

describe('authInterceptor', () => {
  beforeEach(() => localStorage.clear());

  function signedIn() {
    const ctx = setup();
    ctx.auth.login('a@b.co', 'password1').subscribe();
    ctx.ctrl.expectOne('/api/v1/auth/login').flush(response());
    return ctx;
  }

  it('attaches the bearer token to API calls only', () => {
    const { http, ctrl } = signedIn();

    http.get('/api/v1/farms').subscribe();
    expect(ctrl.expectOne('/api/v1/farms').request.headers.get('Authorization')).toBe('Bearer tok');

    http.get('https://other.example.com/data').subscribe();
    expect(ctrl.expectOne('https://other.example.com/data').request.headers.has('Authorization')).toBe(false);
  });

  it('refreshes the token on a 401 and replays the call once', () => {
    const { auth, http, ctrl } = signedIn();
    let body: unknown;

    http.get('/api/v1/farms').subscribe((b) => (body = b));
    ctrl.expectOne('/api/v1/farms').flush({}, { status: 401, statusText: 'Unauthorized' });
    ctrl.expectOne('/api/v1/auth/refresh').flush({ ...response(), accessToken: 'fresh' });

    const retry = ctrl.expectOne('/api/v1/farms');
    expect(retry.request.headers.get('Authorization')).toBe('Bearer fresh');
    retry.flush([{ id: 'f1' }]);

    expect(body).toEqual([{ id: 'f1' }]);
    expect(auth.isAuthenticated()).toBe(true);
  });

  it('shares one refresh between calls that fail together', () => {
    const { http, ctrl } = signedIn();

    http.get('/api/v1/farms').subscribe();
    http.get('/api/v1/cycles').subscribe();
    ctrl.expectOne('/api/v1/farms').flush({}, { status: 401, statusText: 'Unauthorized' });
    ctrl.expectOne('/api/v1/cycles').flush({}, { status: 401, statusText: 'Unauthorized' });

    ctrl.expectOne('/api/v1/auth/refresh').flush({ ...response(), accessToken: 'fresh' });
    ctrl.expectOne('/api/v1/farms').flush([]);
    ctrl.expectOne('/api/v1/cycles').flush([]);
  });

  it('signs the user out when the refresh also fails', () => {
    const { auth, http, ctrl } = signedIn();
    let failed = false;

    http.get('/api/v1/farms').subscribe({ error: () => (failed = true) });
    ctrl.expectOne('/api/v1/farms').flush({}, { status: 401, statusText: 'Unauthorized' });
    ctrl.expectOne('/api/v1/auth/refresh').flush({}, { status: 401, statusText: 'Unauthorized' });

    expect(failed).toBe(true);
    expect(auth.isAuthenticated()).toBe(false);
  });

  it('does not try to refresh when login itself fails', () => {
    const { auth, ctrl } = setup();
    auth.login('a@b.co', 'bad').subscribe({ error: () => undefined });
    ctrl.expectOne('/api/v1/auth/login').flush({}, { status: 401, statusText: 'Unauthorized' });
    ctrl.expectNone('/api/v1/auth/refresh');
    expect(auth.isAuthenticated()).toBe(false);
  });
});
