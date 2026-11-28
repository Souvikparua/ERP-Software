import { HttpEvent, HttpHandlerFn, HttpRequest, HttpResponse } from '@angular/common/http';
import { Observable, of } from 'rxjs';
import { delay } from 'rxjs/operators';
import { appConfig } from '../config/app-config';

/**
 * DEMO MODE - answers every /api call from canned data, so the SPA runs with NO backend.
 *
 * This is what the GitHub Pages build ships (config.js sets `demo: true`), so the frontend can
 * be shown live without hosting SQL Server, RabbitMQ and the .NET services. It is registered
 * FIRST, so it short-circuits a matched request before authInterceptor/errorInterceptor and
 * before anything touches the network. In the real Docker build `appConfig.demo` is false and
 * this interceptor is a no-op pass-through.
 *
 * Nothing here is persisted: writes report success but change no stored state. The banner in
 * the shell makes the demo nature visible, so no figure is mistaken for real data.
 */

const ENVELOPE = (data: unknown, message = '') => ({ success: true, message, data });

const ok = <T>(body: T): Observable<HttpEvent<T>> =>
  of(new HttpResponse({ status: 200, body })).pipe(delay(220)); // 220ms so loading states still show

function page<T>(items: T[]) {
  return ENVELOPE({
    items,
    totalCount: items.length,
    pageNumber: 1,
    pageSize: Math.max(items.length, 20),
    totalPages: 1,
    hasPreviousPage: false,
    hasNextPage: false,
  });
}

// --- canned data -------------------------------------------------------------------------
const DEMO_USERS = [
  { userName: 'admin', fullName: 'Souvik Parua', email: 'admin@smarterp.local', roles: ['Admin', 'Employee'] },
  { userName: 'hr.manager', fullName: 'Ananya Sharma', email: 'hr.manager@smarterp.local', roles: ['HR', 'Employee'] },
  { userName: 'sales.exec', fullName: 'Rahul Verma', email: 'sales.exec@smarterp.local', roles: ['Sales', 'Employee'] },
  { userName: 'inventory.officer', fullName: 'Priya Nair', email: 'inventory.officer@smarterp.local', roles: ['Inventory', 'Employee'] },
  { userName: 'employee', fullName: 'Arjun Mehta', email: 'employee@smarterp.local', roles: ['Employee'] },
];

const DEPARTMENTS = [
  { id: 'd1', name: 'Engineering', code: 'ENG', head: 'Souvik Parua', isActive: true, employeeCount: 14, createdAtUtc: '2026-01-10T09:00:00Z' },
  { id: 'd2', name: 'Human Resources', code: 'HR', head: 'Ananya Sharma', isActive: true, employeeCount: 4, createdAtUtc: '2026-01-10T09:00:00Z' },
  { id: 'd3', name: 'Sales', code: 'SAL', head: 'Rahul Verma', isActive: true, employeeCount: 9, createdAtUtc: '2026-01-10T09:00:00Z' },
  { id: 'd4', name: 'Finance', code: 'FIN', head: 'Meera Iyer', isActive: true, employeeCount: 5, createdAtUtc: '2026-01-10T09:00:00Z' },
  { id: 'd5', name: 'Operations', code: 'OPS', head: 'Vikram Singh', isActive: true, employeeCount: 7, createdAtUtc: '2026-01-10T09:00:00Z' },
  { id: 'd6', name: 'Procurement', code: 'PRC', head: 'Priya Nair', isActive: false, employeeCount: 3, createdAtUtc: '2026-01-10T09:00:00Z' },
];

const DESIGNATIONS = [
  { id: 'g1', title: 'Software Engineer', code: 'SE', isActive: true },
  { id: 'g2', title: 'Senior Engineer', code: 'SSE', isActive: true },
  { id: 'g3', title: 'HR Manager', code: 'HRM', isActive: true },
  { id: 'g4', title: 'Sales Executive', code: 'SX', isActive: true },
  { id: 'g5', title: 'Accountant', code: 'ACC', isActive: true },
];

const EMP_NAMES = [
  ['Souvik', 'Parua', 'd1', 'g2', 'Active', 92000],
  ['Ananya', 'Sharma', 'd2', 'g3', 'Active', 78000],
  ['Rahul', 'Verma', 'd3', 'g4', 'Active', 61000],
  ['Priya', 'Nair', 'd6', 'g4', 'OnLeave', 59000],
  ['Vikram', 'Singh', 'd5', 'g2', 'Active', 84000],
  ['Meera', 'Iyer', 'd4', 'g5', 'Active', 67000],
  ['Arjun', 'Mehta', 'd1', 'g1', 'Active', 54000],
  ['Kavya', 'Reddy', 'd3', 'g4', 'Active', 58000],
  ['Rohan', 'Das', 'd1', 'g1', 'OnLeave', 52000],
  ['Sneha', 'Joshi', 'd2', 'g3', 'Active', 71000],
];

function users() {
  return page(
    DEMO_USERS.map((u, i) => ({
      id: `u${i + 1}`,
      userName: u.userName,
      email: u.email,
      fullName: u.fullName,
      isActive: true,
      isLockedOut: false,
      lastLoginAtUtc: '2026-11-28T08:30:00Z',
      createdAtUtc: '2026-01-05T09:00:00Z',
      roles: u.roles,
    })),
  );
}

function employees() {
  const deptName = (id: string) => DEPARTMENTS.find((d) => d.id === id)?.name ?? '';
  const desigTitle = (id: string) => DESIGNATIONS.find((d) => d.id === id)?.title ?? null;
  return page(
    EMP_NAMES.map((e, i) => {
      const [first, last, deptId, desigId, status, salary] = e as [string, string, string, string, string, number];
      return {
        id: `e${i + 1}`,
        code: `EMP${String(i + 1).padStart(4, '0')}`,
        firstName: first,
        lastName: last,
        fullName: `${first} ${last}`,
        email: `${first.toLowerCase()}.${last.toLowerCase()}@smarterp.local`,
        phone: `+91 98${String(76500000 + i * 137).slice(0, 8)}`,
        departmentId: deptId,
        departmentName: deptName(deptId),
        designationId: desigId,
        designationTitle: desigTitle(desigId),
        joiningDate: '2026-02-01T00:00:00Z',
        salary,
        status,
        photoUrl: null,
        userId: null,
        createdAtUtc: '2026-02-01T09:00:00Z',
      };
    }),
  );
}

function authUser(userNameOrEmail: string) {
  const match = DEMO_USERS.find((u) => u.userName === userNameOrEmail || u.email === userNameOrEmail) ?? DEMO_USERS[0];
  return {
    id: `u-${match.userName}`,
    userName: match.userName,
    email: match.email,
    fullName: match.fullName,
    employeeId: null,
    roles: match.roles,
  };
}

function loginResponse(body: unknown) {
  const req = (body ?? {}) as { userNameOrEmail?: string };
  const user = authUser(req.userNameOrEmail ?? 'admin');
  const farFuture = new Date(Date.now() + 365 * 24 * 60 * 60 * 1000).toISOString(); // never expires in a demo
  return ENVELOPE(
    {
      accessToken: `demo.${btoa(user.userName)}.token`,
      accessTokenExpiresAtUtc: farFuture,
      refreshToken: 'demo-refresh-token',
      refreshTokenExpiresAtUtc: farFuture,
      user,
    },
    'Signed in (demo).',
  );
}

export function demoInterceptor(req: HttpRequest<unknown>, next: HttpHandlerFn): Observable<HttpEvent<unknown>> {
  if (!appConfig.demo) {
    return next(req);
  }

  const path = new URL(req.url, location.origin).pathname;
  const is = (suffix: string) => path.endsWith(suffix);
  const m = req.method.toUpperCase();

  // Only /api is faked; real static assets pass through.
  if (!path.includes('/api/') && !path.endsWith('/api')) {
    return next(req);
  }

  // --- auth ---
  if (m === 'POST' && is('/api/auth/login')) return ok(loginResponse(req.body));
  if (m === 'POST' && is('/api/auth/refresh')) return ok(loginResponse({ userNameOrEmail: 'admin' }));
  if (m === 'POST' && is('/api/auth/logout')) return ok(ENVELOPE(null, 'Signed out.'));

  // --- reads that the built screens use ---
  if (m === 'GET' && is('/api/employees/summary'))
    return ok(ENVELOPE({ totalEmployees: EMP_NAMES.length, activeEmployees: 8, onLeaveEmployees: 2, totalDepartments: DEPARTMENTS.length }));
  if (m === 'GET' && is('/api/users')) return ok(users());
  if (m === 'GET' && is('/api/departments/options')) return ok(ENVELOPE(DEPARTMENTS));
  if (m === 'GET' && is('/api/designations/options')) return ok(ENVELOPE(DESIGNATIONS));
  if (m === 'GET' && /\/api\/departments$/.test(path)) return ok(page(DEPARTMENTS));
  if (m === 'GET' && /\/api\/employees$/.test(path)) return ok(employees());

  // --- writes: succeed visibly but change nothing (demo) ---
  if (m === 'POST' || m === 'PUT') {
    const echo = { id: `demo-${Date.now()}`, ...(req.body as object) };
    return ok(ENVELOPE(echo, 'Demo mode: changes are not saved.'));
  }
  if (m === 'DELETE') return ok(ENVELOPE(null, 'Demo mode: changes are not saved.'));

  // Anything else under /api: a benign empty success the services already tolerate.
  return ok(ENVELOPE(null));
}
