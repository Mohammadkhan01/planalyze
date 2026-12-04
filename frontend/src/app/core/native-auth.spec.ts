import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Capacitor } from '@capacitor/core';
import { provideRouter } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { authInterceptor } from './auth.interceptor';
import { AuthService } from './auth.service';
import { AuthResponse } from './models';
import { refreshTokenStore, saveServerUrl } from './native';

const session = (refreshToken?: string): AuthResponse => ({
  accessToken: 'tok',
  expiresAtUtc: new Date(Date.now() + 3_600_000).toISOString(),
  user: { id: '1', email: 'a@b.co', displayName: 'Ada', role: 'Owner', tenantId: 't1', tenantName: 'Green Valley' },
  refreshToken,
});

function setup() {
  TestBed.configureTestingModule({
    providers: [provideRouter([]), provideHttpClient(withInterceptors([authInterceptor])), provideHttpClientTesting()],
  });
  return { auth: TestBed.inject(AuthService), http: TestBed.inject(HttpClient), ctrl: TestBed.inject(HttpTestingController) };
}

async function signIn(auth: AuthService, ctrl: HttpTestingController): Promise<void> {
  const done = firstValueFrom(auth.login('a@b.co', 'password1'));
  ctrl.expectOne('https://farm.example.com/api/v1/auth/login').flush(session('r1'));
  await done;
}

const tick = () => new Promise((r) => setTimeout(r, 0));

describe('phone app', () => {
  let stored: string | null;

  beforeEach(() => {
    localStorage.clear();
    stored = null;
    saveServerUrl('https://farm.example.com');
    vi.spyOn(Capacitor, 'isNativePlatform').mockReturnValue(true);
    vi.spyOn(refreshTokenStore, 'get').mockImplementation(async () => stored);
    vi.spyOn(refreshTokenStore, 'set').mockImplementation(async (t: string) => void (stored = t));
    vi.spyOn(refreshTokenStore, 'clear').mockImplementation(async () => void (stored = null));
  });
  afterEach(() => vi.restoreAllMocks());

  it('calls the farm server, says it is the app, and keeps the refresh token in secure storage', async () => {
    const { auth, ctrl } = setup();
    const done = firstValueFrom(auth.login('a@b.co', 'password1'));
    const req = ctrl.expectOne('https://farm.example.com/api/v1/auth/login');
    expect(req.request.headers.get('X-FarmOps-Client')).toBe('native');
    req.flush(session('r1'));
    await done;

    expect(stored).toBe('r1');
    expect(JSON.stringify({ ...localStorage })).not.toContain('r1');
    expect(auth.isAuthenticated()).toBe(true);
  });

  it('sends the stored token in the body to refresh, and saves the rotated one before finishing', async () => {
    const { auth, ctrl } = setup();
    stored = 'r1';
    const done = firstValueFrom(auth.refresh());
    await tick();
    const req = ctrl.expectOne('https://farm.example.com/api/v1/auth/refresh');
    expect(req.request.body).toEqual({ refreshToken: 'r1' });
    req.flush(session('r2'));

    expect(await done).toBe(true);
    expect(stored).toBe('r2');
  });

  it('does not call the server to refresh when there is no stored token', async () => {
    const { auth, ctrl } = setup();
    expect(await firstValueFrom(auth.refresh())).toBe(false);
    ctrl.expectNone('https://farm.example.com/api/v1/auth/refresh');
  });

  it('sends the token on logout and forgets it afterwards', async () => {
    const { auth, ctrl } = setup();
    await signIn(auth, ctrl);
    auth.logout(false);
    await tick();
    const req = ctrl.expectOne('https://farm.example.com/api/v1/auth/logout');
    expect(req.request.body).toEqual({ refreshToken: 'r1' });
    req.flush(null);
    await tick();
    expect(stored).toBeNull();
  });

  it('keeps the token when the server cannot be reached, so the sign-out can finish later', async () => {
    const { auth, ctrl } = setup();
    await signIn(auth, ctrl);
    auth.logout(false);
    await tick();
    ctrl.expectOne('https://farm.example.com/api/v1/auth/logout').error(new ProgressEvent('error'));
    await tick();
    expect(stored).toBe('r1');
  });

  it('reads from the last good answer when the server cannot be reached', async () => {
    const { http, ctrl } = setup();
    const first = firstValueFrom(http.get<{ n: number }>('/api/v1/farms'));
    ctrl.expectOne('https://farm.example.com/api/v1/farms').flush({ n: 7 });
    await first;

    const offline = firstValueFrom(http.get<{ n: number }>('/api/v1/farms'));
    ctrl.expectOne('https://farm.example.com/api/v1/farms').error(new ProgressEvent('error'));
    expect(await offline).toEqual({ n: 7 });
  });

  it('does not hide a real server error behind an old answer', async () => {
    const { http, ctrl } = setup();
    const first = firstValueFrom(http.get('/api/v1/farms'));
    ctrl.expectOne('https://farm.example.com/api/v1/farms').flush({ n: 7 });
    await first;

    const again = firstValueFrom(http.get('/api/v1/farms'));
    ctrl.expectOne('https://farm.example.com/api/v1/farms').flush({ title: 'boom' }, { status: 500, statusText: 'Server Error' });
    await expect(again).rejects.toMatchObject({ status: 500 });
  });
});

describe('browser', () => {
  it('keeps using relative addresses, no app header and no stored token', () => {
    localStorage.clear();
    const { auth, ctrl } = setup();
    const set = vi.spyOn(refreshTokenStore, 'set');
    auth.login('a@b.co', 'password1').subscribe();
    const req = ctrl.expectOne('/api/v1/auth/login');
    expect(req.request.headers.has('X-FarmOps-Client')).toBe(false);
    req.flush(session());
    expect(set).not.toHaveBeenCalled();
  });
});
