import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { ActivatedRoute, Router } from '@angular/router';
import { appConfig } from '../../../core/config/app-config';
import { ApiResponse, ErrorCodes } from '../../../core/models/auth.models';
import { AuthService } from '../../../core/services/auth.service';

@Component({
  selector: 'app-login',
  standalone: true,
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCheckboxModule,
    MatFormFieldModule,
    MatIconModule,
    MatInputModule,
    MatProgressSpinnerModule,
  ],
  templateUrl: './login.html',
  styleUrl: './login.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LoginComponent {
  private readonly fb = inject(FormBuilder);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  readonly isSubmitting = signal(false);
  readonly showPassword = signal(false);

  /**
   * Server-side failures that are not field-level: wrong credentials, locked account.
   * Rendered above the form rather than as a toast, because the user is looking here.
   */
  readonly formError = signal<string | null>(null);

  /** True once the account is locked, so we can offer something more useful than "try again". */
  readonly isLockedOut = signal(false);

  readonly showDemoCredentials = !appConfig.isProduction;

  readonly form = this.fb.nonNullable.group({
    // No minLength on login. The password either matches the stored hash or it does not;
    // rejecting a short one client-side leaks that no account has a short password, and locks
    // out anyone whose password predates a policy change.
    userNameOrEmail: ['', [Validators.required, Validators.maxLength(256)]],
    password: ['', [Validators.required, Validators.maxLength(256)]],
    rememberMe: [true],
  });

  togglePasswordVisibility(): void {
    this.showPassword.update((shown) => !shown);
  }

  /** Fills the form from the demo card. Development only. */
  useDemoAccount(userName: string): void {
    this.form.patchValue({ userNameOrEmail: userName, password: 'SmartERP@2026' });
  }

  submit(): void {
    this.formError.set(null);
    this.isLockedOut.set(false);

    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.isSubmitting.set(true);
    const { userNameOrEmail, password } = this.form.getRawValue();

    this.auth.login({ userNameOrEmail, password }).subscribe({
      next: () => {
        this.isSubmitting.set(false);
        const returnUrl = this.route.snapshot.queryParamMap.get('returnUrl') ?? '/dashboard';
        void this.router.navigateByUrl(returnUrl);
      },
      error: (error: unknown) => {
        this.isSubmitting.set(false);
        this.handleLoginError(error);
      },
    });
  }

  private handleLoginError(error: unknown): void {
    if (!(error instanceof HttpErrorResponse)) {
      this.formError.set('Something went wrong. Please try again.');
      return;
    }

    const body = error.error as ApiResponse | undefined;

    // Field-level validation (empty username) comes back as 400 with an `errors` map keyed by
    // camelCase property name - exactly the control names above. Bind them straight on.
    if (error.status === 400 && body?.errors) {
      for (const [field, messages] of Object.entries(body.errors)) {
        this.form.get(field)?.setErrors({ server: messages[0] });
      }
      return;
    }

    if (error.status === 0) {
      this.formError.set('Cannot reach the server. Is the gateway running on port 5000?');
      return;
    }

    // 429 comes from the GATEWAY's rate limiter, not from Identity, so it carries no ApiResponse
    // body. Falling through to the `?? 'Invalid username or password.'` default below tells a user
    // with the correct password that it is wrong - so they retype it, hit the limiter again, and
    // conclude the system is broken. Say what actually happened.
    if (error.status === 429) {
      // The gateway now returns an ApiResponse body on 429, so prefer its message - it already
      // knows the exact window. Retry-After is the fallback, and is only readable because the
      // gateway lists it in WithExposedHeaders; CORS hides response headers from JS otherwise.
      const retryAfter = error.headers.get('Retry-After');
      const fallback = `Too many sign-in attempts. Please wait ${retryAfter ? `${retryAfter} seconds` : 'a minute'} and try again.`;
      this.formError.set(body?.message ?? fallback);
      return;
    }

    if (error.status >= 500) {
      this.formError.set('The sign-in service is unavailable. Please try again shortly.');
      return;
    }

    // The server returns one message for wrong-password and unknown-user alike, on purpose:
    // distinguishing them hands an attacker a staff directory. Do not try to be helpful here.
    const message = body?.message ?? 'Invalid username or password.';
    this.formError.set(message);

    // ACCOUNT_LOCKED is only ever returned when the password was CORRECT, so it is safe to
    // acknowledge - whoever is reading it already knows the password.
    if (message.toLowerCase().includes('locked')) {
      this.isLockedOut.set(true);
    }
  }

  protected readonly ErrorCodes = ErrorCodes;
}
