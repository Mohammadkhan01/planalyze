import { Routes } from '@angular/router';
import { authGuard, financeGuard, guestGuard } from './core/auth.guard';

const auth = () => import('./features/auth/auth-page').then((m) => m.AuthPage);

export const routes: Routes = [
  { path: 'connect', loadComponent: () => import('./features/connect/connect-page').then((m) => m.ConnectPage) },
  { path: 'login', canActivate: [guestGuard], data: { mode: 'login' }, loadComponent: auth },
  { path: 'register', canActivate: [guestGuard], data: { mode: 'register' }, loadComponent: auth },
  {
    path: '',
    pathMatch: 'full',
    canActivate: [authGuard, financeGuard],
    loadComponent: () => import('./features/dashboard/dashboard-page').then((m) => m.DashboardPage),
  },
  {
    path: 'today',
    canActivate: [authGuard, financeGuard],
    loadComponent: () => import('./features/operations/operations-page').then((m) => m.OperationsPage),
  },
  {
    path: 'activity',
    pathMatch: 'full',
    canActivate: [authGuard],
    loadComponent: () => import('./features/activity/activity-index-page').then((m) => m.ActivityIndexPage),
  },
  {
    path: 'activity/:slug',
    canActivate: [authGuard],
    loadComponent: () => import('./features/activity/activity-page').then((m) => m.ActivityPage),
  },
  {
    path: 'expenses',
    canActivate: [authGuard, financeGuard],
    loadComponent: () => import('./features/expenses/expenses-page').then((m) => m.ExpensesPage),
  },
  {
    path: 'account',
    canActivate: [authGuard],
    loadComponent: () => import('./features/account/account-page').then((m) => m.AccountPage),
  },
  {
    path: 'setup',
    canActivate: [authGuard],
    loadComponent: () => import('./features/setup/setup-page').then((m) => m.SetupPage),
  },
  {
    path: 'routine',
    canActivate: [authGuard],
    loadComponent: () => import('./features/routine/routine-page').then((m) => m.RoutinePage),
  },
  {
    path: 'collect',
    canActivate: [authGuard],
    loadComponent: () => import('./features/collect/collect-page').then((m) => m.CollectPage),
  },
  {
    path: 'buyers',
    canActivate: [authGuard, financeGuard],
    loadComponent: () => import('./features/buyers/buyers-page').then((m) => m.BuyersPage),
  },
  {
    path: 'livestock',
    canActivate: [authGuard],
    loadComponent: () => import('./features/livestock/livestock-page').then((m) => m.LivestockPage),
  },
  {
    path: 'stock',
    canActivate: [authGuard],
    loadComponent: () => import('./features/stock/stock-page').then((m) => m.StockPage),
  },
  {
    path: 'wages',
    canActivate: [authGuard, financeGuard],
    loadComponent: () => import('./features/wages/wages-page').then((m) => m.WagesPage),
  },
  {
    path: 'performance',
    canActivate: [authGuard, financeGuard],
    loadComponent: () => import('./features/performance/performance-page').then((m) => m.PerformancePage),
  },
  {
    path: 'suppliers',
    canActivate: [authGuard, financeGuard],
    loadComponent: () => import('./features/suppliers/suppliers-page').then((m) => m.SuppliersPage),
  },
  {
    path: 'cashbook',
    canActivate: [authGuard, financeGuard],
    loadComponent: () => import('./features/cashbook/cashbook-page').then((m) => m.CashbookPage),
  },
  {
    path: 'eid-plan',
    canActivate: [authGuard, financeGuard],
    loadComponent: () => import('./features/animals/eid-plan-page').then((m) => m.EidPlanPage),
  },
  {
    path: 'animals',
    pathMatch: 'full',
    canActivate: [authGuard],
    loadComponent: () => import('./features/animals/animals-page').then((m) => m.AnimalsPage),
  },
  {
    path: 'animals/milk',
    canActivate: [authGuard],
    loadComponent: () => import('./features/animals/milk-sheet-page').then((m) => m.MilkSheetPage),
  },
  {
    path: 'animals/:id',
    canActivate: [authGuard],
    loadComponent: () => import('./features/animals/animal-detail-page').then((m) => m.AnimalDetailPage),
  },
  { path: 'cycles', redirectTo: 'activity' },
  { path: '**', redirectTo: '' },
];
