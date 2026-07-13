import { DecimalPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { appConfig } from '../../core/config/app-config';
import { ApiResponse } from '../../core/models/auth.models';
import { AuthService } from '../../core/services/auth.service';

interface HrSummary {
  totalEmployees: number;
  activeEmployees: number;
  onLeaveEmployees: number;
  totalDepartments: number;
}

interface Stat {
  label: string;
  value: number;
  icon: string;
}

interface PendingModule {
  name: string;
  icon: string;
  figures: string;
}

@Component({
  selector: 'app-dashboard',
  standalone: true,
  imports: [DecimalPipe, MatIconModule, MatButtonModule],
  templateUrl: './dashboard.html',
  styleUrl: './dashboard.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DashboardComponent {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthService);

  readonly user = this.auth.user;

  readonly summary = signal<HrSummary | null>(null);
  readonly isLoading = signal(true);
  readonly loadFailed = signal(false);

  /**
   * Real figures, from the live HR service. The dashboard was designed to span five services
   * (docs/UI-DESIGN.md §6.1); only Identity and HR exist, so it shows what genuinely has a source
   * and is honest about the rest below - no fabricated numbers.
   */
  readonly stats = computed<Stat[]>(() => {
    const s = this.summary();
    if (!s) {
      return [];
    }
    return [
      { label: 'Total Employees', value: s.totalEmployees, icon: 'groups' },
      { label: 'Active', value: s.activeEmployees, icon: 'badge' },
      { label: 'On Leave', value: s.onLeaveEmployees, icon: 'event_busy' },
      { label: 'Departments', value: s.totalDepartments, icon: 'apartment' },
    ];
  });

  /** Modules whose figures will appear here once their service is built. Named, not faked. */
  readonly pendingModules: PendingModule[] = [
    { name: 'Sales', icon: 'shopping_cart', figures: 'Revenue, orders, invoices' },
    { name: 'Purchase', icon: 'local_shipping', figures: 'Vendors, POs, goods received' },
    { name: 'Inventory', icon: 'inventory_2', figures: 'Products, stock, low-stock alerts' },
    { name: 'Finance', icon: 'account_balance_wallet', figures: 'Expenses, income, profit & loss' },
  ];

  constructor() {
    // Authenticated-only summary endpoint; works for every role, scoped to the caller's tenant.
    this.http
      .get<ApiResponse<HrSummary>>(`${appConfig.apiBaseUrl}/api/employees/summary`)
      .subscribe({
        next: (response) => {
          this.summary.set(response.data ?? null);
          this.isLoading.set(false);
        },
        error: () => {
          this.isLoading.set(false);
          this.loadFailed.set(true);
        },
      });
  }
}
