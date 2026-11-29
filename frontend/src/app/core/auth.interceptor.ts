import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, throwError } from 'rxjs';
import { AuthService } from './auth.service';

const AUTH_ENDPOINTS = ['/api/v1/auth/login', '/api/v1/auth/register'];

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);

  if (!req.url.startsWith('/api/')) return next(req);

  const token = auth.token();
  const authed = token ? req.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : req;

  return next(authed).pipe(
    catchError((error: unknown) => {
      const isAuthCall = AUTH_ENDPOINTS.some((u) => req.url.startsWith(u));
      if (error instanceof HttpErrorResponse && error.status === 401 && !isAuthCall && token) {
        auth.logout();
      }
      return throwError(() => error);
    }),
  );
};
