import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from './auth.service';

export const authGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  return auth.isAuthenticated() ? true : inject(Router).createUrlTree(['/login']);
};

export const guestGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  return auth.isAuthenticated() ? inject(Router).createUrlTree(['/']) : true;
};

/** Workers cannot see money. The API enforces this too; the guard only avoids a dead-end page. */
export const financeGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  return auth.canSeeFinance() ? true : inject(Router).createUrlTree(['/activity']);
};
