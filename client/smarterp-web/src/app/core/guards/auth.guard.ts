import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from '../services/auth.service';
import { ErpRole } from '../models/auth.models';

/**
 * Blocks a route unless the user is signed in, remembering where they were headed.
 *
 * This is a convenience, not a security control. Every guard here runs in the browser, where
 * the user controls the debugger. The actual enforcement is `[Authorize(Policy = ...)]` on the
 * controller and `AuthorizationPolicy` on the gateway route. A guard that is bypassed shows an
 * empty screen; a missing server policy leaks data.
 */
export const authGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  const router = inject(Router);

  if (auth.isAuthenticated()) {
    return true;
  }

  // returnUrl, so signing in lands the user where they were going rather than on the dashboard.
  return router.createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
};

/**
 * Blocks a route unless the user holds one of `roles`.
 *
 * Mirrors the server's policy semantics: ANY of the listed roles is enough, matching
 * `RequireRole(roles)` in ErpPolicies. Redirects to the dashboard rather than to login -
 * the user IS signed in, and bouncing them to a login form they have already completed
 * is the most confusing possible response to "you lack permission".
 */
export const roleGuard = (...roles: ErpRole[]): CanActivateFn => {
  return (_route, state) => {
    const auth = inject(AuthService);
    const router = inject(Router);

    if (!auth.isAuthenticated()) {
      return router.createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
    }

    return auth.hasAnyRole(...roles) ? true : router.createUrlTree(['/dashboard']);
  };
};

/** Keeps a signed-in user off the login page. */
export const guestGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  const router = inject(Router);

  return auth.isAuthenticated() ? router.createUrlTree(['/dashboard']) : true;
};
