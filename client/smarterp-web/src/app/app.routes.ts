import { Routes } from '@angular/router';
import { authGuard, guestGuard, roleGuard } from './core/guards/auth.guard';
import { ErpRoles } from './core/models/auth.models';

/**
 * Every feature is lazy-loaded. The login page is the only thing most users see before they
 * are authenticated, and shipping the entire ERP in the initial bundle to render a form with
 * two inputs is how a 250 kB app becomes a 2 MB one.
 */
export const routes: Routes = [
  {
    path: 'login',
    canActivate: [guestGuard],
    title: 'Sign in · SmartERP',
    loadComponent: () => import('./features/auth/login/login').then((m) => m.LoginComponent),
  },
  {
    path: '',
    canActivate: [authGuard],
    loadComponent: () => import('./layout/shell/shell').then((m) => m.ShellComponent),
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
      {
        path: 'dashboard',
        title: 'Dashboard · SmartERP',
        loadComponent: () => import('./features/dashboard/dashboard').then((m) => m.DashboardComponent),
      },
      {
        path: 'users',
        // Mirrors ErpPolicies.CanManageUsers on the server. The guard hides the screen;
        // UsersController is what actually refuses the request.
        canActivate: [roleGuard(ErpRoles.Admin)],
        title: 'Users & Roles · SmartERP',
        loadComponent: () => import('./features/users/user-list').then((m) => m.UserListComponent),
      },
    ],
  },
  { path: '**', redirectTo: '' },
];
