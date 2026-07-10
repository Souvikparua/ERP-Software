import { HttpErrorResponse, HttpEvent, HttpHandlerFn, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { inject } from '@angular/core';
import { MatSnackBar } from '@angular/material/snack-bar';
import { Observable, throwError } from 'rxjs';
import { catchError } from 'rxjs/operators';
import { ApiResponse } from '../models/auth.models';

/**
 * Turns a failed response into a toast, once, in one place.
 *
 * Every endpoint returns the same `ApiResponse` envelope, so there is exactly one shape to
 * unwrap. Components never write `catchError(() => this.snackBar.open(...))`.
 *
 * Two deliberate silences:
 *
 *  - **401** produces no toast. The auth interceptor is already refreshing, and the user has
 *    done nothing wrong. Toasting "Unauthorized" every time a 15-minute token expires trains
 *    people to ignore toasts.
 *  - **Validation failures (400 with `errors`)** produce no toast either. Those belong on the
 *    form control that caused them, not floating over the corner of the screen. The component
 *    reads `error.error.errors` and calls `setErrors` on the matching control.
 */
export const errorInterceptor: HttpInterceptorFn = (
  request: HttpRequest<unknown>,
  next: HttpHandlerFn,
): Observable<HttpEvent<unknown>> => {
  const snackBar = inject(MatSnackBar);

  return next(request).pipe(
    catchError((error: unknown) => {
      if (!(error instanceof HttpErrorResponse)) {
        return throwError(() => error);
      }

      const body = error.error as ApiResponse | undefined;
      const isFieldValidation = error.status === 400 && !!body?.errors;

      if (error.status !== 401 && !isFieldValidation) {
        snackBar.open(messageFor(error, body), 'Dismiss', {
          duration: 6000,
          horizontalPosition: 'end',
          verticalPosition: 'top',
          panelClass: 'erp-toast--error',
        });
      }

      return throwError(() => error);
    }),
  );
};

function messageFor(error: HttpErrorResponse, body: ApiResponse | undefined): string {
  // status 0 means the request never reached a server: DNS, CORS, offline, or the gateway is
  // down. `error.message` here is a browser string about a failed fetch, which helps nobody.
  if (error.status === 0) {
    return 'Cannot reach the server. Check your connection and try again.';
  }

  if (error.status === 403) {
    return body?.message ?? 'You do not have permission to perform this action.';
  }

  if (error.status >= 500) {
    // The server deliberately withholds detail on a 500 outside Development, but it always
    // returns a traceId. Show it: it is the only thing that turns "it broke" into a log query.
    const traceId = body?.traceId ? ` (trace ${body.traceId})` : '';
    return `${body?.message ?? 'Something went wrong on our side.'}${traceId}`;
  }

  return body?.message ?? 'The request could not be completed.';
}
