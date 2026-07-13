import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog, MatDialogModule } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSnackBar } from '@angular/material/snack-bar';
import { Subject, debounceTime, distinctUntilChanged } from 'rxjs';
import { Department, Employee } from '../hr.models';
import { HrService } from '../hr.service';
import { EmployeeFormComponent, EmployeeFormData } from './employee-form';

@Component({
  selector: 'app-employee-list',
  standalone: true,
  imports: [CurrencyPipe, DatePipe, MatIconModule, MatButtonModule, MatProgressBarModule, MatDialogModule],
  templateUrl: './employee-list.html',
  styleUrl: './employee-list.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class EmployeeListComponent {
  private readonly hr = inject(HrService);
  private readonly dialog = inject(MatDialog);
  private readonly snackBar = inject(MatSnackBar);

  private readonly search$ = new Subject<void>();

  readonly rows = signal<Employee[]>([]);
  readonly total = signal(0);
  readonly pageNumber = signal(1);
  readonly pageSize = signal(10);
  readonly isLoading = signal(true);

  readonly departments = signal<Department[]>([]);
  search = '';
  departmentId = '';

  readonly rangeFrom = computed(() => (this.total() === 0 ? 0 : (this.pageNumber() - 1) * this.pageSize() + 1));
  readonly rangeTo = computed(() => Math.min(this.pageNumber() * this.pageSize(), this.total()));
  readonly totalPages = computed(() => Math.ceil(this.total() / this.pageSize()));

  constructor() {
    this.hr.getDepartmentOptions().subscribe((d) => this.departments.set(d));

    // Debounce the free-text search so a request fires once the user pauses.
    this.search$.pipe(debounceTime(300), distinctUntilChanged(() => false)).subscribe(() => {
      this.pageNumber.set(1);
      this.load();
    });

    this.load();
  }

  load(): void {
    this.isLoading.set(true);
    this.hr
      .getEmployees({
        pageNumber: this.pageNumber(),
        pageSize: this.pageSize(),
        search: this.search.trim() || undefined,
        departmentId: this.departmentId || undefined,
        sortBy: 'code',
      })
      .subscribe({
        next: (page) => {
          this.rows.set(page.items);
          this.total.set(page.totalCount);
          this.isLoading.set(false);
        },
        error: () => this.isLoading.set(false),
      });
  }

  onSearchInput(event: Event): void {
    this.search = (event.target as HTMLInputElement).value;
    this.search$.next();
  }

  onDepartmentChange(event: Event): void {
    this.departmentId = (event.target as HTMLSelectElement).value;
    this.pageNumber.set(1);
    this.load();
  }

  previousPage(): void {
    if (this.pageNumber() > 1) {
      this.pageNumber.update((n) => n - 1);
      this.load();
    }
  }

  nextPage(): void {
    if (this.pageNumber() < this.totalPages()) {
      this.pageNumber.update((n) => n + 1);
      this.load();
    }
  }

  create(): void {
    this.openForm({});
  }

  edit(employee: Employee): void {
    this.openForm({ employee });
  }

  remove(employee: Employee): void {
    if (!confirm(`Delete employee "${employee.fullName}" (${employee.code})? This cannot be undone.`)) {
      return;
    }

    this.hr.deleteEmployee(employee.id).subscribe({
      next: () => {
        this.snackBar.open(`${employee.fullName} deleted.`, 'Dismiss', { duration: 4000, horizontalPosition: 'end', verticalPosition: 'top' });
        // If we deleted the last row on a page, step back a page.
        if (this.rows().length === 1 && this.pageNumber() > 1) {
          this.pageNumber.update((n) => n - 1);
        }
        this.load();
      },
      error: () => undefined,
    });
  }

  statusClass(status: string): string {
    switch (status) {
      case 'Active': return 'erp-status-pill--success';
      case 'OnLeave': return 'erp-status-pill--warning';
      case 'Terminated': return 'erp-status-pill--danger';
      default: return 'erp-status-pill--neutral';
    }
  }

  private openForm(data: EmployeeFormData): void {
    this.dialog
      .open(EmployeeFormComponent, { data, width: '760px', autoFocus: 'first-tabbable' })
      .afterClosed()
      .subscribe((saved?: Employee) => {
        if (saved) {
          this.load();
        }
      });
  }
}
