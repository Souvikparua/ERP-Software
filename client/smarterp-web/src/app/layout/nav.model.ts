import { ErpRole, ErpRoles } from '../core/models/auth.models';

/**
 * The admin navigation, and the single source of truth the router reads too.
 *
 * ## Built vs coming-soon
 *
 * `built: true` means the module's screen and its route exist. Everything else routes to the
 * ComingSoon placeholder, so a click NEVER 404s and never looks broken - it lands on an intentional
 * "this is on the roadmap" page. As each module ships, it flips its own `built` flag to true and
 * points its route at the real component; nothing else changes.
 *
 * This reconciles two earlier requests: the full product structure IS visible (a real admin console,
 * not a two-item stub), and none of it reads as a bug (no dead greyed rows).
 *
 * ## Roles
 *
 * Admin is the super-user and appears in every group. Functional roles see their own area plus the
 * shared surfaces (dashboard, notifications, reports). The sidebar hides what a role cannot use; the
 * route guard and the server enforce it. If they disagree, this list is what is wrong.
 */

const ADMIN: ErpRole[] = [ErpRoles.Admin];

export interface NavChild {
  label: string;
  /** Route path without a leading slash, e.g. 'hr/employees'. */
  path: string;
  /** The screen and route exist. Default false -> ComingSoon. */
  built?: boolean;
}

export interface NavEntry {
  label: string;
  /** Material icon name (filled set). Groups and direct links both need one for the collapsed rail. */
  icon: string;
  /** Undefined -> every authenticated user sees it. */
  roles?: ErpRole[];
  /** A collapsible group. Mutually exclusive with `path`. */
  children?: NavChild[];
  /** A direct link (no children). Path without a leading slash. */
  path?: string;
  built?: boolean;
  /** A non-navigation action rather than a route, e.g. sign out. */
  action?: 'logout';
}

export const NAV: NavEntry[] = [
  { label: 'Dashboard', icon: 'dashboard', path: 'dashboard', built: true },

  {
    label: 'Organization',
    icon: 'apartment',
    roles: ADMIN,
    children: [
      { label: 'Company Profile', path: 'organization/company' },
      { label: 'Branch Management', path: 'organization/branches' },
      { label: 'Departments', path: 'organization/departments', built: true },
      { label: 'Designations', path: 'organization/designations' },
    ],
  },
  {
    label: 'User Management',
    icon: 'manage_accounts',
    roles: ADMIN,
    children: [
      { label: 'Users', path: 'users', built: true },
      { label: 'Roles', path: 'user-management/roles' },
      { label: 'Permissions', path: 'user-management/permissions' },
      { label: 'Teams', path: 'user-management/teams' },
      { label: 'Login History', path: 'user-management/login-history' },
    ],
  },
  {
    label: 'Human Resources',
    icon: 'groups',
    roles: [ErpRoles.Admin, ErpRoles.HR],
    children: [
      { label: 'Employees', path: 'hr/employees', built: true },
      { label: 'Attendance', path: 'hr/attendance' },
      { label: 'Leave Management', path: 'hr/leave' },
      { label: 'Payroll', path: 'hr/payroll' },
      { label: 'Performance', path: 'hr/performance' },
      { label: 'Recruitment', path: 'hr/recruitment' },
    ],
  },
  {
    label: 'Sales',
    icon: 'shopping_cart',
    roles: [ErpRoles.Admin, ErpRoles.Sales],
    children: [
      { label: 'Customers', path: 'sales/customers' },
      { label: 'Leads', path: 'sales/leads' },
      { label: 'Quotations', path: 'sales/quotations' },
      { label: 'Sales Orders', path: 'sales/orders' },
      { label: 'Invoices', path: 'sales/invoices' },
      { label: 'Payments', path: 'sales/payments' },
      { label: 'Returns', path: 'sales/returns' },
    ],
  },
  {
    label: 'Purchase',
    icon: 'local_shipping',
    roles: [ErpRoles.Admin, ErpRoles.Inventory],
    children: [
      { label: 'Vendors', path: 'purchase/vendors' },
      { label: 'Purchase Requests', path: 'purchase/requests' },
      { label: 'Purchase Orders', path: 'purchase/orders' },
      { label: 'Goods Received (GRN)', path: 'purchase/grn' },
      { label: 'Purchase Returns', path: 'purchase/returns' },
    ],
  },
  {
    label: 'Inventory',
    icon: 'inventory_2',
    roles: [ErpRoles.Admin, ErpRoles.Inventory],
    children: [
      { label: 'Products', path: 'inventory/products' },
      { label: 'Categories', path: 'inventory/categories' },
      { label: 'Brands', path: 'inventory/brands' },
      { label: 'Units', path: 'inventory/units' },
      { label: 'Warehouses', path: 'inventory/warehouses' },
      { label: 'Stock', path: 'inventory/stock' },
      { label: 'Stock Transfer', path: 'inventory/stock-transfer' },
      { label: 'Stock Adjustment', path: 'inventory/stock-adjustment' },
      { label: 'Barcode / QR Code', path: 'inventory/barcode' },
    ],
  },
  {
    label: 'Finance',
    icon: 'account_balance_wallet',
    roles: ADMIN,
    children: [
      { label: 'Accounts', path: 'finance/accounts' },
      { label: 'Expenses', path: 'finance/expenses' },
      { label: 'Income', path: 'finance/income' },
      { label: 'Bank Accounts', path: 'finance/bank-accounts' },
      { label: 'Transactions', path: 'finance/transactions' },
      { label: 'Taxes', path: 'finance/taxes' },
      { label: 'Budget', path: 'finance/budget' },
    ],
  },
  {
    label: 'Projects',
    icon: 'folder_special',
    roles: ADMIN,
    children: [
      { label: 'Projects', path: 'projects/list' },
      { label: 'Tasks', path: 'projects/tasks' },
      { label: 'Kanban Board', path: 'projects/kanban' },
      { label: 'Time Tracking', path: 'projects/time-tracking' },
    ],
  },
  {
    label: 'Assets',
    icon: 'devices_other',
    roles: ADMIN,
    children: [
      { label: 'Company Assets', path: 'assets/list' },
      { label: 'Asset Assignment', path: 'assets/assignment' },
      { label: 'Maintenance', path: 'assets/maintenance' },
      { label: 'Warranty', path: 'assets/warranty' },
    ],
  },
  {
    label: 'Documents',
    icon: 'folder_open',
    roles: ADMIN,
    children: [
      { label: 'File Manager', path: 'documents/files' },
      { label: 'Contracts', path: 'documents/contracts' },
      { label: 'Employee Documents', path: 'documents/employee' },
      { label: 'Customer Documents', path: 'documents/customer' },
    ],
  },
  {
    label: 'Reports',
    icon: 'bar_chart',
    roles: [ErpRoles.Admin, ErpRoles.HR, ErpRoles.Sales, ErpRoles.Inventory],
    children: [
      { label: 'Sales Report', path: 'reports/sales' },
      { label: 'Purchase Report', path: 'reports/purchase' },
      { label: 'Inventory Report', path: 'reports/inventory' },
      { label: 'Finance Report', path: 'reports/finance' },
      { label: 'HR Report', path: 'reports/hr' },
      { label: 'Tax Report', path: 'reports/tax' },
      { label: 'Profit & Loss', path: 'reports/profit-loss' },
      { label: 'Dashboard Analytics', path: 'reports/analytics' },
    ],
  },
  {
    label: 'Approval Center',
    icon: 'fact_check',
    roles: ADMIN,
    children: [
      { label: 'Leave Approval', path: 'approvals/leave' },
      { label: 'Purchase Approval', path: 'approvals/purchase' },
      { label: 'Expense Approval', path: 'approvals/expense' },
      { label: 'Invoice Approval', path: 'approvals/invoice' },
    ],
  },

  { label: 'Notifications', icon: 'notifications', path: 'notifications' },
  { label: 'Messages', icon: 'chat', path: 'messages' },
  { label: 'AI Assistant', icon: 'smart_toy', path: 'ai-assistant' },

  {
    label: 'Settings',
    icon: 'settings',
    roles: ADMIN,
    children: [
      { label: 'General Settings', path: 'settings/general' },
      { label: 'Email Settings', path: 'settings/email' },
      { label: 'SMS Settings', path: 'settings/sms' },
      { label: 'Notification Settings', path: 'settings/notifications' },
      { label: 'Security', path: 'settings/security' },
      { label: 'Backup & Restore', path: 'settings/backup' },
      { label: 'API Keys', path: 'settings/api-keys' },
      { label: 'Feature Flags', path: 'settings/feature-flags' },
      { label: 'System Configuration', path: 'settings/system' },
    ],
  },

  { label: 'Audit Logs', icon: 'history', path: 'audit-logs', roles: ADMIN },

  {
    label: 'System Health',
    icon: 'monitor_heart',
    roles: ADMIN,
    children: [
      { label: 'API Status', path: 'system-health/api' },
      { label: 'Database Status', path: 'system-health/database' },
      { label: 'RabbitMQ', path: 'system-health/rabbitmq' },
      { label: 'Background Jobs', path: 'system-health/jobs' },
      { label: 'Cache Status', path: 'system-health/cache' },
    ],
  },
];

/** A flattened navigable entry, carrying the group it came from for the ComingSoon page and routing. */
export interface FlatNavLink {
  label: string;
  path: string;
  group: string;
  built: boolean;
}

/**
 * Every navigable path in the sidebar, flattened. The router generates a route for each of these -
 * built ones to their real component, the rest to ComingSoon - so the sidebar and the route table
 * can never drift out of sync.
 */
export function flattenNav(): FlatNavLink[] {
  const links: FlatNavLink[] = [];

  for (const entry of NAV) {
    if (entry.action) {
      continue;
    }

    if (entry.path) {
      links.push({ label: entry.label, path: entry.path, group: entry.label, built: entry.built ?? false });
    }

    for (const child of entry.children ?? []) {
      links.push({ label: child.label, path: child.path, group: entry.label, built: child.built ?? false });
    }
  }

  return links;
}
