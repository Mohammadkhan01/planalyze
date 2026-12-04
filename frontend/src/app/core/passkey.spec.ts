import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { describe, expect, it, vi } from 'vitest';
import { authInterceptor } from './auth.interceptor';
import { AuthService } from './auth.service';
import { AuthResponse } from './models';
import { deviceLabel, toBytes, toText, wasCancelled } from './passkey';
import { PasskeyService } from './passkey.service';

const session: AuthResponse = {
  accessToken: 'tok',
  expiresAtUtc: new Date(Date.now() + 3_600_000).toISOString(),
  user: { id: 'w1', email: 'w@b.co', displayName: 'Rahim', role: 'Worker', tenantId: 't1', tenantName: 'Green Valley' },
};

describe('passkey helpers', () => {
  it('turns base64url text into bytes and back without padding or unsafe characters', () => {
    const bytes = new Uint8Array([251, 255, 254, 0, 1, 2, 3]);
    const text = toText(bytes.buffer);
    expect(text).toBe('-__-AAECAw');
    expect(Array.from(toBytes(text))).toEqual(Array.from(bytes));
  });

  it('treats a closed prompt as a cancel, and anything else as a real error', () => {
    expect(wasCancelled(new DOMException('closed', 'NotAllowedError'))).toBe(true);
    expect(wasCancelled(new DOMException('closed', 'AbortError'))).toBe(true);
    expect(wasCancelled(new DOMException('bad', 'SecurityError'))).toBe(false);
    expect(wasCancelled(new Error('x'))).toBe(false);
  });

  it('names a phone in words a person recognises', () => {
    expect(deviceLabel('Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 Chrome/126.0 Mobile Safari/537.36')).toBe('Chrome on Android');
    expect(deviceLabel('Mozilla/5.0 (iPhone; CPU iPhone OS 17_5 like Mac OS X) AppleWebKit/605.1.15 Version/17.5 Mobile Safari/604.1')).toBe('Safari on iPhone');
    expect(deviceLabel('Mozilla/5.0 (Windows NT 10.0) Chrome/126.0 Edg/126.0')).toBe('Edge on Windows');
  });
});

describe('signing in with a face or fingerprint', () => {
  function setup(signIn: () => Promise<AuthResponse | null>) {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
        { provide: PasskeyService, useValue: { signIn } },
      ],
    });
    return { auth: TestBed.inject(AuthService), http: TestBed.inject(HttpClient), ctrl: TestBed.inject(HttpTestingController) };
  }

  it('starts a session the same way a password sign-in does', async () => {
    const { auth } = setup(async () => session);
    expect(await auth.loginWithPasskey()).toEqual(session);
    expect(auth.isAuthenticated()).toBe(true);
    expect(auth.user()?.displayName).toBe('Rahim');
    expect(auth.canSeeFinance()).toBe(false);
    expect(localStorage.getItem('farmops.signedin')).toBe('1');
    expect(JSON.stringify({ ...localStorage })).not.toContain('tok');
  });

  it('stays signed out when the person closes the phone prompt', async () => {
    const { auth } = setup(async () => null);
    expect(await auth.loginWithPasskey()).toBeNull();
    expect(auth.isAuthenticated()).toBe(false);
  });

  it('stays signed out and passes the error on when the server refuses', async () => {
    const refused = new Error('refused');
    const { auth } = setup(vi.fn().mockRejectedValue(refused));
    await expect(auth.loginWithPasskey()).rejects.toBe(refused);
    expect(auth.isAuthenticated()).toBe(false);
  });

  it('does not try to refresh a session when the sign-in itself is refused', async () => {
    TestBed.resetTestingModule();
    localStorage.setItem('farmops.signedin', '1');
    localStorage.setItem('farmops.profile', JSON.stringify(session.user));
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(withInterceptors([authInterceptor])), provideHttpClientTesting()],
    });
    const http = TestBed.inject(HttpClient);
    const ctrl = TestBed.inject(HttpTestingController);
    const failed = new Promise<number>((resolve) => http.post('/api/v1/auth/passkeys/login', {}).subscribe({ error: (e) => resolve(e.status) }));
    ctrl.expectOne('/api/v1/auth/passkeys/login').flush({ title: 'no' }, { status: 401, statusText: 'Unauthorized' });
    expect(await failed).toBe(401);
    ctrl.expectNone('/api/v1/auth/refresh');
  });
});
