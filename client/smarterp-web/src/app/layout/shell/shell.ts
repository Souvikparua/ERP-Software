import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatDividerModule } from '@angular/material/divider';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { MatTooltipModule } from '@angular/material/tooltip';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from '../../core/services/auth.service';
import { ThemeService } from '../../core/services/theme.service';
import { NAV_SECTIONS, NavItem, NavSection } from '../nav-items';

@Component({
  selector: 'app-shell',
  standalone: true,
  imports: [
    RouterOutlet,
    RouterLink,
    RouterLinkActive,
    MatIconModule,
    MatButtonModule,
    MatMenuModule,
    MatDividerModule,
    MatTooltipModule,
  ],
  templateUrl: './shell.html',
  styleUrl: './shell.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ShellComponent {
  private readonly auth = inject(AuthService);
  private readonly theme = inject(ThemeService);

  readonly user = this.auth.user;
  readonly resolvedTheme = this.theme.resolved;

  /** Collapsed renders the 72px dark navy rail from the mockup. */
  readonly isCollapsed = signal(readCollapsedPreference());

  /** Drives the mobile drawer. Separate from `isCollapsed` - they behave differently. */
  readonly isMobileOpen = signal(false);

  /**
   * The navigation the current user actually sees.
   *
   * Two filters, then empty sections are dropped:
   *  - `disabled` items (modules whose service is still a skeleton) are hidden entirely. Showing a
   *    real product's nav pointing at pages that do not exist looks broken, not honest - a greyed
   *    "not built yet" row reads as a bug to anyone who did not write it. A module reappears the
   *    moment its `disabled` flag is removed in nav-items.ts, which is the one edit each new module
   *    makes to light up its sidebar entry.
   *  - items the user's roles do not grant are removed, so an `Employee` never sees a "Modules"
   *    heading with nothing under it.
   */
  readonly sections = computed<NavSection[]>(() => {
    const roles = this.auth.roles();

    return NAV_SECTIONS.map((section) => ({
      ...section,
      items: section.items.filter(
        (item) => !item.disabled && (!item.roles || item.roles.some((r) => roles.includes(r))),
      ),
    })).filter((section) => section.items.length > 0);
  });

  readonly initials = computed(() => {
    const name = this.user()?.fullName ?? '';
    return name
      .split(' ')
      .filter(Boolean)
      .slice(0, 2)
      .map((part) => part[0]!.toUpperCase())
      .join('');
  });

  /** The highest-privilege role, for the label under the avatar. */
  readonly primaryRole = computed(() => {
    const roles = this.user()?.roles ?? [];
    const order = ['Admin', 'HR', 'Sales', 'Inventory', 'Employee'];
    return order.find((role) => roles.includes(role)) ?? 'User';
  });

  toggleSidebar(): void {
    this.isCollapsed.update((collapsed) => {
      const next = !collapsed;
      localStorage.setItem('smarterp.sidebarCollapsed', String(next));
      return next;
    });
  }

  toggleMobileNav(): void {
    this.isMobileOpen.update((open) => !open);
  }

  closeMobileNav(): void {
    this.isMobileOpen.set(false);
  }

  toggleTheme(): void {
    this.theme.toggle();
  }

  logout(): void {
    this.auth.logout();
  }

  /** Keeps @for from re-rendering the whole list when one badge changes. */
  trackByRoute(_index: number, item: NavItem): string {
    return item.route;
  }
}

function readCollapsedPreference(): boolean {
  return localStorage.getItem('smarterp.sidebarCollapsed') === 'true';
}
