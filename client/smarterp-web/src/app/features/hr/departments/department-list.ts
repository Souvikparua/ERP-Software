import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog, MatDialogModule } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSnackBar } from '@angular/material/snack-bar';
import { Subject, debounceTime, distinctUntilChanged, switchMap } from 'rxjs';
import { Department } from '../hr.models';
import { HrService } from '../hr.service';
import { DepartmentFormComponent, DepartmentFormData } from './department-form';

@Component({
  selector: 'app-department-list',
  standalone: true,
  imports: [MatIconModule, MatButtonModule, MatProgressBarModule, MatDialogModule],
  templateUrl: './department-list.html',
  styleUrl: './department-list.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DepartmentListComponent {
  private readonly hr = inject(HrService);
  private readonly dialog = inject(MatDialog);
  private readonly snackBar = inject(MatSnackBar);

  private readonly search$ = new Subject<string>();
  private currentSearch = '';

  readonly rows = signal<Department[]>([]);
  readonly total = signal(0);
  readonly isLoading = signal(true);

  constructor() {
    // Debounced search: one request after the user stops typing, latest wins.
    this.search$
      .pipe(
        debounceTime(300),
        distinctUntilChanged(),
        switchMap((term) => {
          this.isLoading.set(true);
          this.currentSearch = term;
          return this.hr.getDepartments({ pageSize: 100, search: term, sortBy: 'name' });
        }),
      )
      .subscribe({
        next: (page) => {
          this.rows.set(page.items);
          this.total.set(page.totalCount);
          this.isLoading.set(false);
        },
        error: () => this.isLoading.set(false),
      });

    this.load();
  }

  load(): void {
    this.isLoading.set(true);
    this.hr.getDepartments({ pageSize: 100, search: this.currentSearch, sortBy: 'name' }).subscribe({
      next: (page) => {
        this.rows.set(page.items);
        this.total.set(page.totalCount);
        this.isLoading.set(false);
      },
      error: () => this.isLoading.set(false),
    });
  }

  onSearch(event: Event): void {
    this.search$.next((event.target as HTMLInputElement).value.trim());
  }

  create(): void {
    this.openForm({});
  }

  edit(department: Department): void {
    this.openForm({ department });
  }

  remove(department: Department): void {
    if (!confirm(`Delete department "${department.name}"? This cannot be undone.`)) {
      return;
    }

    this.hr.deleteDepartment(department.id).subscribe({
      next: () => {
        this.snackBar.open(`Department "${department.name}" deleted.`, 'Dismiss', { duration: 4000, horizontalPosition: 'end', verticalPosition: 'top' });
        this.load();
      },
      // 422 (has employees) is toasted by errorInterceptor.
      error: () => undefined,
    });
  }

  private openForm(data: DepartmentFormData): void {
    this.dialog
      .open(DepartmentFormComponent, { data, width: '620px', autoFocus: 'first-tabbable' })
      .afterClosed()
      .subscribe((saved?: Department) => {
        if (saved) {
          this.load();
        }
      });
  }
}
