import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from './auth.service';

export const authGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  if (!auth.isAuthenticated()) return router.createUrlTree(['/login']);
  // A temporary password from the owner must be replaced before anything else.
  if (auth.mustChangePassword?.() && !state?.url?.startsWith('/account')) return router.createUrlTree(['/account']);
  return true;
};

export const guestGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  return auth.isAuthenticated() ? inject(Router).createUrlTree(['/']) : true;
};

/** Workers cannot see money. The API enforces this too; the guard only avoids a dead-end page. */
export const financeGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  return auth.canSeeFinance() ? true : inject(Router).createUrlTree(['/routine']);
};
