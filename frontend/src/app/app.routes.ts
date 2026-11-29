import { Routes } from '@angular/router';
import { authGuard, financeGuard, guestGuard } from './core/auth.guard';

const auth = () => import('./features/auth/auth-page').then((m) => m.AuthPage);

export const routes: Routes = [
  { path: 'login', canActivate: [guestGuard], data: { mode: 'login' }, loadComponent: auth },
  { path: 'register', canActivate: [guestGuard], data: { mode: 'register' }, loadComponent: auth },
  {
    path: '',
    pathMatch: 'full',
    canActivate: [authGuard, financeGuard],
    loadComponent: () => import('./features/dashboard/dashboard-page').then((m) => m.DashboardPage),
  },
  {
    path: 'expenses',
    canActivate: [authGuard, financeGuard],
    loadComponent: () => import('./features/expenses/expenses-page').then((m) => m.ExpensesPage),
  },
  {
    path: 'cycles',
    canActivate: [authGuard],
    loadComponent: () => import('./features/cycles/cycles-page').then((m) => m.CyclesPage),
  },
  {
    path: 'setup',
    canActivate: [authGuard],
    loadComponent: () => import('./features/setup/setup-page').then((m) => m.SetupPage),
  },
  { path: '**', redirectTo: '' },
];
