import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatSelectModule } from '@angular/material/select';
import { forkJoin } from 'rxjs';
import { ApiResponse } from '../../../core/models/auth.models';
import { Department, Designation, EMPLOYMENT_STATUSES, Employee } from '../hr.models';
import { HrService } from '../hr.service';

export interface EmployeeFormData {
  employee?: Employee;
}

@Component({
  selector: 'app-employee-form',
  standalone: true,
  imports: [
    ReactiveFormsModule, MatDialogModule, MatFormFieldModule, MatInputModule,
    MatSelectModule, MatButtonModule, MatProgressSpinnerModule,
  ],
  templateUrl: './employee-form.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class EmployeeFormComponent {
  private readonly fb = inject(FormBuilder);
  private readonly hr = inject(HrService);
  private readonly dialogRef = inject(MatDialogRef<EmployeeFormComponent, Employee>);
  private readonly data = inject<EmployeeFormData>(MAT_DIALOG_DATA);

  readonly isEdit = !!this.data.employee;
  readonly isSaving = signal(false);
  readonly isLoadingOptions = signal(true);
  readonly departments = signal<Department[]>([]);
  readonly designations = signal<Designation[]>([]);
  readonly statuses = EMPLOYMENT_STATUSES;

  private readonly e = this.data.employee;

  readonly form = this.fb.nonNullable.group({
    code: [{ value: this.e?.code ?? '', disabled: this.isEdit }, [Validators.required, Validators.maxLength(24), Validators.pattern(/^[A-Za-z0-9_-]+$/)]],
    firstName: [this.e?.firstName ?? '', [Validators.required, Validators.maxLength(64)]],
    lastName: [this.e?.lastName ?? '', [Validators.required, Validators.maxLength(64)]],
    email: [this.e?.email ?? '', [Validators.required, Validators.email, Validators.maxLength(256)]],
    phone: [this.e?.phone ?? ''],
    departmentId: [this.e?.departmentId ?? '', [Validators.required]],
    designationId: [this.e?.designationId ?? ''],
    joiningDate: [this.e?.joiningDate ?? '', [Validators.required]],
    salary: [this.e?.salary ?? 0, [Validators.required, Validators.min(0)]],
    status: [this.e?.status ?? 'Active'],
  });

  constructor() {
    // Both dropdowns' options, in parallel.
    forkJoin({
      departments: this.hr.getDepartmentOptions(),
      designations: this.hr.getDesignationOptions(),
    }).subscribe({
      next: ({ departments, designations }) => {
        this.departments.set(departments);
        this.designations.set(designations);
        this.isLoadingOptions.set(false);
      },
      error: () => this.isLoadingOptions.set(false),
    });
  }

  save(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.isSaving.set(true);
    const v = this.form.getRawValue();
    const phone = v.phone.trim() || null;
    const designationId = v.designationId || null;

    const request$ = this.isEdit
      ? this.hr.updateEmployee(this.e!.id, {
          firstName: v.firstName, lastName: v.lastName, email: v.email, phone,
          departmentId: v.departmentId, designationId, joiningDate: v.joiningDate, salary: v.salary, status: v.status,
        })
      : this.hr.createEmployee({
          code: v.code, firstName: v.firstName, lastName: v.lastName, email: v.email, phone,
          departmentId: v.departmentId, designationId, joiningDate: v.joiningDate, salary: v.salary,
        });

    request$.subscribe({
      next: (employee) => this.dialogRef.close(employee),
      error: (error: unknown) => {
        this.isSaving.set(false);
        if (error instanceof HttpErrorResponse && error.status === 400) {
          const body = error.error as ApiResponse | undefined;
          for (const [field, messages] of Object.entries(body?.errors ?? {})) {
            this.form.get(field)?.setErrors({ server: messages[0] });
          }
        }
      },
    });
  }
}
