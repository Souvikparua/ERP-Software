import { DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { appConfig } from '../../core/config/app-config';
import { ApiResponse, PagedResult } from '../../core/models/auth.models';

interface UserRow {
  id: string;
  userName: string;
  email: string;
  fullName: string;
  isActive: boolean;
  isLockedOut: boolean;
  lastLoginAtUtc: string | null;
  createdAtUtc: string;
  roles: string[];
}

@Component({
  selector: 'app-user-list',
  standalone: true,
  imports: [DatePipe, MatIconModule, MatButtonModule, MatProgressBarModule],
  templateUrl: './user-list.html',
  styleUrl: './user-list.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class UserListComponent {
  private readonly http = inject(HttpClient);

  readonly rows = signal<UserRow[]>([]);
  readonly total = signal(0);
  readonly isLoading = signal(true);
  readonly loadFailed = signal(false);

  constructor() {
    this.load();
  }

  load(): void {
    this.isLoading.set(true);
    this.loadFailed.set(false);

    // Real call, through the gateway, with the bearer token attached by authInterceptor.
    // The gateway's route requires an authenticated user; UsersController additionally
    // requires ErpPolicies.CanManageUsers, which is Admin only.
    this.http
      .get<ApiResponse<PagedResult<UserRow>>>(`${appConfig.apiBaseUrl}/api/users`, {
        params: { pageNumber: 1, pageSize: 25, sortBy: 'userName' },
      })
      .subscribe({
        next: (response) => {
          this.rows.set(response.data?.items ?? []);
          this.total.set(response.data?.totalCount ?? 0);
          this.isLoading.set(false);
        },
        error: () => {
          // errorInterceptor already toasted. Here we only need the empty state.
          this.isLoading.set(false);
          this.loadFailed.set(true);
        },
      });
  }

  /** Highest-privilege role first, so the badge column reads sensibly. */
  sortedRoles(roles: string[]): string[] {
    const order = ['Admin', 'HR', 'Sales', 'Inventory', 'Employee'];
    return [...roles].sort((a, b) => order.indexOf(a) - order.indexOf(b));
  }
}
