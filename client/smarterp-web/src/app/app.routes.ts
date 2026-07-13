import { Route, Routes } from '@angular/router';
import { authGuard, guestGuard, roleGuard } from './core/guards/auth.guard';
import { ErpRoles } from './core/models/auth.models';
import { flattenNav } from './layout/nav.model';

/**
 * The screens that actually exist, keyed by their nav path. Everything else in the nav model gets a
 * generated ComingSoon route, so the sidebar can show the whole product without any link 404-ing.
 * A module goes live by adding its path here and flipping `built` in the nav model.
 */
const BUILT_ROUTES: Record<string, Route> = {
  dashboard: {
    path: 'dashboard',
    title: 'Dashboard · SmartERP',
    loadComponent: () => import('./features/dashboard/dashboard').then((m) => m.DashboardComponent),
  },
  users: {
    path: 'users',
    // Mirrors ErpPolicies.CanManageUsers on the server. The guard hides the screen;
    // UsersController is what actually refuses the request.
    canActivate: [roleGuard(ErpRoles.Admin)],
    title: 'Users & Roles · SmartERP',
    loadComponent: () => import('./features/users/user-list').then((m) => m.UserListComponent),
  },
  'organization/departments': {
    path: 'organization/departments',
    canActivate: [roleGuard(ErpRoles.Admin)],
    title: 'Departments · SmartERP',
    loadComponent: () => import('./features/hr/departments/department-list').then((m) => m.DepartmentListComponent),
  },
  'hr/employees': {
    path: 'hr/employees',
    // HR's own screen. The server refuses without employees:view; this guard just hides it.
    canActivate: [roleGuard(ErpRoles.Admin, ErpRoles.HR)],
    title: 'Employees · SmartERP',
    loadComponent: () => import('./features/hr/employees/employee-list').then((m) => m.EmployeeListComponent),
  },
};

/**
 * One ComingSoon route per not-yet-built nav path. The feature label and its group ride in `data`
 * so the single ComingSoon component can name whichever screen the user landed on.
 */
function comingSoonRoutes(): Routes {
  return flattenNav()
    .filter((link) => !link.built)
    .map((link) => ({
      path: link.path,
      title: `${link.label} · SmartERP`,
      data: { title: link.label, group: link.group },
      loadComponent: () => import('./features/coming-soon/coming-soon').then((m) => m.ComingSoonComponent),
    }));
}

const shellChildren: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
  ...Object.values(BUILT_ROUTES),
  ...comingSoonRoutes(),
];

/**
 * Every feature is lazy-loaded. Shipping the entire ERP in the initial bundle to render a login form
 * with two inputs is how a 250 kB app becomes a 2 MB one; the ComingSoon component is loaded once and
 * shared by every not-yet-built route.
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
    children: shellChildren,
  },
  { path: '**', redirectTo: '' },
];
