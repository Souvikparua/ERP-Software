import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { HttpErrorResponse } from '@angular/common/http';
import { ApiResponse } from '../../../core/models/auth.models';
import { Department } from '../hr.models';
import { HrService } from '../hr.service';

/** Data passed when opening the dialog. `department` present => edit, absent => create. */
export interface DepartmentFormData {
  department?: Department;
}

@Component({
  selector: 'app-department-form',
  standalone: true,
  imports: [
    ReactiveFormsModule, MatDialogModule, MatFormFieldModule, MatInputModule,
    MatCheckboxModule, MatButtonModule, MatProgressSpinnerModule,
  ],
  templateUrl: './department-form.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DepartmentFormComponent {
  private readonly fb = inject(FormBuilder);
  private readonly hr = inject(HrService);
  private readonly dialogRef = inject(MatDialogRef<DepartmentFormComponent, Department>);
  private readonly data = inject<DepartmentFormData>(MAT_DIALOG_DATA);

  readonly isEdit = !!this.data.department;
  readonly isSaving = signal(false);

  readonly form = this.fb.nonNullable.group({
    name: [this.data.department?.name ?? '', [Validators.required, Validators.maxLength(128)]],
    code: [this.data.department?.code ?? '', [Validators.required, Validators.maxLength(16), Validators.pattern(/^[A-Za-z0-9_-]+$/)]],
    head: [this.data.department?.head ?? ''],
    isActive: [this.data.department?.isActive ?? true],
  });

  save(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.isSaving.set(true);
    const value = this.form.getRawValue();
    const head = value.head.trim() || null;

    const request$ = this.isEdit
      ? this.hr.updateDepartment(this.data.department!.id, { name: value.name, code: value.code, head, isActive: value.isActive })
      : this.hr.createDepartment({ name: value.name, code: value.code, head });

    request$.subscribe({
      next: (department) => this.dialogRef.close(department),
      error: (error: unknown) => {
        this.isSaving.set(false);
        this.applyServerErrors(error);
      },
    });
  }

  private applyServerErrors(error: unknown): void {
    if (error instanceof HttpErrorResponse && error.status === 400) {
      const body = error.error as ApiResponse | undefined;
      for (const [field, messages] of Object.entries(body?.errors ?? {})) {
        this.form.get(field)?.setErrors({ server: messages[0] });
      }
    }
    // 409 (duplicate code) and others are toasted by errorInterceptor.
  }
}
