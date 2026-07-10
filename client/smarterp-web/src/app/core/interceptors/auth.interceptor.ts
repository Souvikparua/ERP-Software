import { HttpErrorResponse, HttpEvent, HttpHandlerFn, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { inject } from '@angular/core';
import { Observable, throwError } from 'rxjs';
import { catchError, finalize, shareReplay, switchMap } from 'rxjs/operators';
import { AuthService } from '../services/auth.service';
import { TokenStorageService } from '../services/token-storage.service';

/**
 * The single refresh currently in flight, or null.
 *
 * ## Why this exists
 *
 * The dashboard fires eight parallel calls. When the access token expires, all eight get a 401
 * at the same instant. Without coordination all eight POST /api/auth/refresh with the same
 * token: the first rotates it, and the other seven present a token that was just burned.
 *
 * The server reads that - correctly - as a REPLAY, revokes the entire descendant chain and
 * every active session, and signs the user out. The user would be ejected every fifteen
 * minutes, and the security log would fill with replay alerts caused entirely by our own client.
 *
 * So: the first 401 starts a refresh, everyone else subscribes to the same observable.
 *
 * `shareReplay` rather than a BehaviorSubject: an error must reach every parked subscriber. A
 * BehaviorSubject carrying `string | null` cannot signal failure - pushing `null` gets dropped
 * by the `filter` that waits for a token, and the parked requests hang forever.
 */
let refreshInFlight$: Observable<string> | null = null;

/** Must never carry a bearer token, and must never trigger a refresh. */
const ANONYMOUS_PATHS = ['/api/auth/login', '/api/auth/refresh', '/api/auth/logout'];

export const authInterceptor: HttpInterceptorFn = (
  request: HttpRequest<unknown>,
  next: HttpHandlerFn,
): Observable<HttpEvent<unknown>> => {
  const storage = inject(TokenStorageService);
  const auth = inject(AuthService);

  if (ANONYMOUS_PATHS.some((path) => request.url.includes(path))) {
    return next(request);
  }

  const token = storage.accessToken;
  const authorised = token ? withBearer(request, token) : request;

  return next(authorised).pipe(
    catchError((error: unknown) => {
      if (!(error instanceof HttpErrorResponse)) {
        return throwError(() => error);
      }

      // 403 is deliberately NOT a refresh trigger. It means "I know exactly who you are and
      // the answer is still no." A fresh token carries the same roles and earns the same 403,
      // so retrying is a wasted round trip that hides an authorisation bug behind a refresh.
      //
      // 401 means "I do not know who you are" - that, a new token can fix.
      if (error.status !== 401 || !storage.refreshToken) {
        return throwError(() => error);
      }

      return refreshThenRetry(request, next, auth);
    }),
  );
};

function withBearer(request: HttpRequest<unknown>, token: string): HttpRequest<unknown> {
  return request.clone({ setHeaders: { Authorization: `Bearer ${token}` } });
}

function refreshThenRetry(
  request: HttpRequest<unknown>,
  next: HttpHandlerFn,
  auth: AuthService,
): Observable<HttpEvent<unknown>> {
  refreshInFlight$ ??= auth.refresh().pipe(
    // Reset before the value propagates, so the next expiry starts a fresh refresh rather
    // than replaying a token that has since been rotated.
    finalize(() => {
      refreshInFlight$ = null;
    }),
    // refCount: false keeps the result available to requests that park a tick late.
    shareReplay({ bufferSize: 1, refCount: false }),
  );

  return refreshInFlight$.pipe(switchMap((token) => next(withBearer(request, token))));
}
