import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, switchMap, throwError } from 'rxjs';
import { AuthService } from './auth.service';
import { apiUrl, isNative } from './native';
import { withOfflineCopy } from './native-cache';

const AUTH_ENDPOINTS = ['/api/v1/auth/login', '/api/v1/auth/register', '/api/v1/auth/refresh', '/api/v1/auth/logout', '/api/v1/auth/passkeys/login'];

export const authInterceptor: HttpInterceptorFn = (original, next) => {
  const auth = inject(AuthService);

  if (!original.url.startsWith('/api/')) return next(original);

  // In the app the page is served from the phone, so calls go to the farm server's address, and say who is asking.
  const req = isNative() ? original.clone({ url: apiUrl(original.url), setHeaders: { 'X-FarmOps-Client': 'native' } }) : original;
  const path = original.url;

  const withToken = (token: string | null) => (token ? req.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : req);
  const isAuthCall = AUTH_ENDPOINTS.some((u) => path.startsWith(u));
  const sentToken = auth.token();

  const call = next(withToken(sentToken)).pipe(
    catchError((error: unknown) => {
      if (!(error instanceof HttpErrorResponse) || error.status !== 401 || isAuthCall || (!sentToken && !auth.offlineSession())) {
        return throwError(() => error);
      }
      // The access token has probably expired. Get a new one from the refresh cookie and replay the call once.
      return auth.refresh().pipe(
        switchError(auth, error),
        switchMap(() => next(withToken(auth.token()))),
      );
    }),
  );

  return isNative() && req.method === 'GET' && req.responseType === 'json' ? withOfflineCopy(original.urlWithParams, call) : call;
};

function switchError(auth: AuthService, original: unknown) {
  return switchMap((ok: boolean) => {
    if (ok) return [true];
    // A refresh that failed for lack of a connection leaves the person signed in; only a refused one ends the session.
    if (!auth.isAuthenticated()) auth.logout();
    return throwError(() => original);
  });
}
