import { CurrencyPipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../core/services/auth.service';

interface KpiCard {
  key: 'sales' | 'purchase' | 'expense' | 'profit';
  label: string;
  value: number;
  deltaPercent: number;
  icon: string;
}

interface StatCard {
  label: string;
  value: number;
  icon: string;
  caption: string;
  link?: string;
}

@Component({
  selector: 'app-dashboard',
  standalone: true,
  imports: [CurrencyPipe, DecimalPipe, MatIconModule, MatButtonModule, RouterLink],
  templateUrl: './dashboard.html',
  styleUrl: './dashboard.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DashboardComponent {
  private readonly auth = inject(AuthService);

  readonly user = this.auth.user;

  /**
   * PLACEHOLDER DATA.
   *
   * These eight figures span Sales, Purchase, Finance, HR and Inventory. No single service can
   * answer that screen, and the DB-per-service topology forbids joining across their databases.
   * The Reporting service owns a read model projected from integration events, and it is not
   * built yet - see docs/UI-DESIGN.md §6.1.
   *
   * They are rendered behind a visible "sample data" banner rather than silently. A dashboard
   * that shows convincing wrong numbers is worse than one that shows none: somebody will quote
   * it in a meeting.
   */
  readonly isSampleData = true;

  readonly kpis: KpiCard[] = [
    { key: 'sales', label: 'Total Sales', value: 2560000, deltaPercent: 12.5, icon: 'shopping_cart' },
    { key: 'purchase', label: 'Total Purchase', value: 1820000, deltaPercent: 8.2, icon: 'local_shipping' },
    { key: 'expense', label: 'Total Expenses', value: 435000, deltaPercent: -3.6, icon: 'payments' },
    { key: 'profit', label: 'Total Profit', value: 685000, deltaPercent: 15.3, icon: 'trending_up' },
  ];

  readonly stats: StatCard[] = [
    { label: 'Total Employees', value: 128, icon: 'groups', caption: '+5 from last month' },
    { label: 'Total Customers', value: 540, icon: 'person_add', caption: '+18 from last month' },
    { label: 'Stock Alerts', value: 12, icon: 'warning', caption: 'View details' },
    { label: 'Pending Invoices', value: 23, icon: 'receipt_long', caption: 'View details' },
  ];

  /**
   * Screen-reader text for a delta.
   *
   * Colour alone must never carry meaning: `+12.5%` in green and `-3.6%` in red are the same
   * grey to a red-green colour-blind user, and silence to a screen reader. The template also
   * renders an arrow glyph.
   */
  deltaLabel(delta: number): string {
    const direction = delta >= 0 ? 'increased' : 'decreased';
    return `${direction} ${Math.abs(delta)} percent from last month`;
  }
}
