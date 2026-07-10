import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatSnackBar } from '@angular/material/snack-bar';
import { ActivatedRoute, Router } from '@angular/router';
import { appConfig } from '../../../core/config/app-config';
import { ApiResponse } from '../../../core/models/auth.models';
import { AuthService } from '../../../core/services/auth.service';

@Component({
  selector: 'app-login',
  standalone: true,
  imports: [ReactiveFormsModule],
  templateUrl: './login.html',
  styleUrl: './login.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LoginComponent {
  private readonly fb = inject(FormBuilder);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly snackBar = inject(MatSnackBar);

  readonly isSubmitting = signal(false);
  readonly showPassword = signal(false);

  /**
   * Failures that are not field-level: wrong credentials, a locked account, a throttle.
   * Rendered above the form rather than as a toast, because that is where the user is looking.
   */
  readonly formError = signal<string | null>(null);

  /** True once the account is locked, so the icon can say something more useful than "error". */
  readonly isLockedOut = signal(false);

  readonly showDemoCredentials = !appConfig.isProduction;

  /** Bound, not hard-coded. A copyright frozen at the year the page was written is a bug. */
  readonly currentYear = new Date().getFullYear();

  readonly form = this.fb.nonNullable.group({
    /**
     * Labelled "Email Address" to match the design, but NOT validated as an email.
     *
     * The API accepts a username or an email (`LoginRequest.UserNameOrEmail`), and the seeded
     * accounts are usernames: `admin`, `hr.manager`. An `Validators.email` here would reject
     * every one of them client-side, before the server ever saw the request.
     *
     * No minLength on the password either. It either matches the stored hash or it does not;
     * a client-side length rule leaks that no account has a short password, and locks out
     * anyone whose password predates a policy change.
     */
    userNameOrEmail: ['', [Validators.required, Validators.maxLength(256)]],
    password: ['', [Validators.required, Validators.maxLength(256)]],
    rememberMe: [true],
  });

  togglePasswordVisibility(): void {
    this.showPassword.update((shown) => !shown);
  }

  /** Fills the form from a demo chip. Development only. */
  useDemoAccount(userName: string): void {
    this.form.patchValue({ userNameOrEmail: userName, password: 'SmartERP@2026' });
  }

  /**
   * Everything the mockup draws but the backend does not implement.
   *
   * The buttons are rendered exactly as designed rather than hidden - the design is the
   * contract - but pressing one says what is true. A control that looks live and silently does
   * nothing is the single most confusing thing a UI can do.
   */
  notImplemented(feature: string): void {
    this.snackBar.open(`${feature} is not configured yet.`, 'Dismiss', {
      duration: 4000,
      horizontalPosition: 'center',
      verticalPosition: 'bottom',
    });
  }

  submit(): void {
    this.formError.set(null);
    this.isLockedOut.set(false);

    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.isSubmitting.set(true);
    const { userNameOrEmail, password, rememberMe } = this.form.getRawValue();

    this.auth.login({ userNameOrEmail, password }, rememberMe).subscribe({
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

    // Field-level validation comes back as 400 with an `errors` map keyed by camelCase property
    // name - exactly the control names above. Bind them straight onto the controls.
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

    // 429 comes from the GATEWAY's rate limiter, not from Identity. It now returns an ApiResponse
    // body, but keep the Retry-After fallback: without WithExposedHeaders on the server, CORS
    // hides that header from JavaScript entirely.
    if (error.status === 429) {
      const retryAfter = error.headers.get('Retry-After');
      const fallback = `Too many sign-in attempts. Please wait ${retryAfter ? `${retryAfter} seconds` : 'a minute'} and try again.`;
      this.formError.set(body?.message ?? fallback);
      return;
    }

    if (error.status >= 500) {
      this.formError.set('The sign-in service is unavailable. Please try again shortly.');
      return;
    }

    // The server returns ONE message for wrong-password and unknown-user alike, on purpose:
    // distinguishing them hands an attacker a staff directory. Do not try to be helpful here.
    const message = body?.message ?? 'Invalid username or password.';
    this.formError.set(message);

    // ACCOUNT_LOCKED is only ever returned when the password was CORRECT, so acknowledging it
    // leaks nothing - whoever is reading it already knows the password.
    if (message.toLowerCase().includes('locked')) {
      this.isLockedOut.set(true);
    }
  }
}
