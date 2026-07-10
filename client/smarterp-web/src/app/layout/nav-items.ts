import { ErpRole, ErpRoles } from '../core/models/auth.models';

export interface NavItem {
  label: string;
  icon: string;
  route: string;
  /** Undefined means every authenticated user sees it. */
  roles?: ErpRole[];
  badge?: number;
  /** Rendered but not navigable. Used for modules that are not built yet. */
  disabled?: boolean;
}

export interface NavSection {
  title: string;
  items: NavItem[];
}

/**
 * The sidebar, exactly as it appears in the mockup.
 *
 * `roles` mirrors ErpPolicies.PolicyRoles on the server. Hiding an item the user cannot use is
 * a courtesy, not a control: the guard blocks the route and the controller blocks the request.
 * If those two disagree with this list, THIS list is the one that is wrong.
 *
 * `disabled: true` marks modules whose service is a project skeleton. Rendering them greyed out
 * is more honest than hiding them - the user can see what the product will be, and clicking one
 * cannot fail with a 404 they have to interpret.
 */
export const NAV_SECTIONS: NavSection[] = [
  {
    title: 'Main',
    items: [
      { label: 'Dashboard', icon: 'dashboard', route: '/dashboard' },
    ],
  },
  {
    title: 'Modules',
    items: [
      { label: 'HR & Payroll', icon: 'groups', route: '/hr', roles: [ErpRoles.Admin, ErpRoles.HR], disabled: true },
      { label: 'Inventory', icon: 'inventory_2', route: '/inventory', roles: [ErpRoles.Admin, ErpRoles.Inventory], disabled: true },
      { label: 'Sales', icon: 'shopping_cart', route: '/sales', roles: [ErpRoles.Admin, ErpRoles.Sales], disabled: true },
      { label: 'Purchase', icon: 'local_shipping', route: '/purchase', roles: [ErpRoles.Admin, ErpRoles.Inventory], disabled: true },
      { label: 'Finance', icon: 'account_balance_wallet', route: '/finance', roles: [ErpRoles.Admin], disabled: true },
      { label: 'Reports', icon: 'bar_chart', route: '/reports', roles: [ErpRoles.Admin, ErpRoles.HR, ErpRoles.Sales, ErpRoles.Inventory], disabled: true },
    ],
  },
  {
    title: 'Settings',
    items: [
      // The only module besides Dashboard that is actually built. Guarded by
      // ErpPolicies.CanManageUsers on the server, which is Admin only.
      { label: 'Users & Roles', icon: 'manage_accounts', route: '/users', roles: [ErpRoles.Admin] },
      { label: 'Preferences', icon: 'tune', route: '/preferences', disabled: true },
    ],
  },
];
