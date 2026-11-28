import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatDividerModule } from '@angular/material/divider';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { MatTooltipModule } from '@angular/material/tooltip';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter, map, startWith } from 'rxjs/operators';
import { appConfig } from '../../core/config/app-config';
import { AuthService } from '../../core/services/auth.service';
import { ThemeService } from '../../core/services/theme.service';
import { NAV, NavEntry } from '../nav.model';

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
  private readonly router = inject(Router);

  readonly user = this.auth.user;
  readonly resolvedTheme = this.theme.resolved;

  /** True only in the no-backend GitHub Pages build; drives the visible "Demo" badge. */
  readonly isDemo = appConfig.demo;

  /** Collapsed renders the 72px dark navy rail; groups show as icons only. */
  readonly isCollapsed = signal(readCollapsedPreference());

  /** Drives the mobile drawer. Separate from `isCollapsed` - they behave differently. */
  readonly isMobileOpen = signal(false);

  /** The active URL as a signal, so the active group highlights and auto-expands reactively. */
  private readonly currentUrl = toSignal(
    this.router.events.pipe(
      filter((e): e is NavigationEnd => e instanceof NavigationEnd),
      map((e) => e.urlAfterRedirects),
      startWith(this.router.url),
    ),
    { initialValue: this.router.url },
  );

  /**
   * The navigation the current user sees: groups whose roles the user lacks are dropped. A group's
   * roles gate the whole group; children are shown when their group is. Admin, the super-user, is in
   * every group's roles and so sees the entire structure.
   */
  readonly nav = computed<NavEntry[]>(() => {
    const roles = this.auth.roles();
    return NAV.filter((entry) => !entry.roles || entry.roles.some((r) => roles.includes(r)));
  });

  /**
   * Groups the user has explicitly opened or closed. A group NOT in this map falls back to
   * auto-expand: the group that owns the current route is open by default. Keeping manual state
   * separate from the auto-expand rule means a signal write never happens inside a reactive read,
   * so there is no effect-writes-to-signal hazard.
   */
  private readonly manualToggle = signal<Map<string, boolean>>(new Map());

  readonly initials = computed(() => {
    const name = this.user()?.fullName ?? '';
    return name.split(' ').filter(Boolean).slice(0, 2).map((part) => part[0]!.toUpperCase()).join('');
  });

  /** The highest-privilege role, for the label under the avatar. */
  readonly primaryRole = computed(() => {
    const roles = this.user()?.roles ?? [];
    const order = ['Admin', 'HR', 'Sales', 'Inventory', 'Employee'];
    return order.find((role) => roles.includes(role)) ?? 'User';
  });

  /** True when the current route lives in this entry (a direct link, or one of a group's children). */
  isGroupActive(entry: NavEntry): boolean {
    const path = this.pathOnly(this.currentUrl());
    if (entry.path) {
      return this.matches(path, entry.path);
    }
    return entry.children?.some((child) => this.matches(path, child.path)) ?? false;
  }

  /** A group is open if the user opened it, or - absent an explicit choice - if it owns the route. */
  isExpanded(entry: NavEntry): boolean {
    const manual = this.manualToggle().get(entry.label);
    return manual ?? this.isGroupActive(entry);
  }

  toggleGroup(entry: NavEntry): void {
    // A group cannot usefully open inside the 72px rail, so a click there expands the rail first.
    if (this.isCollapsed()) {
      this.setCollapsed(false);
      this.manualToggle.update((m) => new Map(m).set(entry.label, true));
      return;
    }

    const open = this.isExpanded(entry);
    this.manualToggle.update((m) => new Map(m).set(entry.label, !open));
  }

  toggleSidebar(): void {
    this.setCollapsed(!this.isCollapsed());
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

  trackByLabel(_index: number, entry: NavEntry): string {
    return entry.label;
  }

  private setCollapsed(value: boolean): void {
    this.isCollapsed.set(value);
    localStorage.setItem('smarterp.sidebarCollapsed', String(value));
  }

  /** Strips the leading slash and any query string, so 'hr/employees' compares cleanly. */
  private pathOnly(url: string): string {
    return url.replace(/^\//, '').split(/[?#]/)[0];
  }

  /** A path matches a nav target if it is that target or a child route under it. */
  private matches(path: string, target: string): boolean {
    return path === target || path.startsWith(`${target}/`);
  }
}

function readCollapsedPreference(): boolean {
  return localStorage.getItem('smarterp.sidebarCollapsed') === 'true';
}
