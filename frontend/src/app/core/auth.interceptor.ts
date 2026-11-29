import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, switchMap, throwError } from 'rxjs';
import { AuthService } from './auth.service';

const AUTH_ENDPOINTS = ['/api/v1/auth/login', '/api/v1/auth/register', '/api/v1/auth/refresh', '/api/v1/auth/logout'];

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);

  if (!req.url.startsWith('/api/')) return next(req);

  const withToken = (token: string | null) => (token ? req.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : req);
  const isAuthCall = AUTH_ENDPOINTS.some((u) => req.url.startsWith(u));
  const sentToken = auth.token();

  return next(withToken(sentToken)).pipe(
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
};

function switchError(auth: AuthService, original: unknown) {
  return switchMap((ok: boolean) => {
    if (ok) return [true];
    // A refresh that failed for lack of a connection leaves the person signed in; only a refused one ends the session.
    if (!auth.isAuthenticated()) auth.logout();
    return throwError(() => original);
  });
}
