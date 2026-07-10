import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, tap, throwError } from 'rxjs';
import { catchError, map } from 'rxjs/operators';
import { appConfig } from '../config/app-config';
import { ApiResponse, AuthResponse, AuthenticatedUser, ErpRole, LoginRequest } from '../models/auth.models';
import { TokenStorageService } from './token-storage.service';

/**
 * Login, refresh, logout, and "who am I".
 *
 * The current user is a signal, so the sidebar and navbar re-render on sign-in without
 * anyone subscribing to anything. Seeded from storage on construction, which is what makes
 * a page reload keep you signed in.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly storage = inject(TokenStorageService);

  private readonly api = `${appConfig.apiBaseUrl}/api/auth`;

  private readonly currentUser = signal<AuthenticatedUser | null>(this.storage.user);

  /** Read-only view for components. */
  readonly user = this.currentUser.asReadonly();

  readonly isAuthenticated = computed(() => this.currentUser() !== null);

  readonly roles = computed(() => this.currentUser()?.roles ?? []);

  /** True when the user holds ANY of the given roles. Matches the server's policy semantics. */
  hasAnyRole(...roles: ErpRole[]): boolean {
    const held = this.roles();
    return roles.some((role) => held.includes(role));
  }

  /**
   * @param remember When false the session is scoped to the tab and dies when it closes.
   *                 The flag never leaves the browser - the server issues the same token pair
   *                 either way, and how long the client keeps it is the client's business.
   */
  login(request: LoginRequest, remember = true): Observable<AuthenticatedUser> {
    return this.http.post<ApiResponse<AuthResponse>>(`${this.api}/login`, request).pipe(
      map((response) => {
        const auth = response.data;
        if (!auth) {
          // A 200 with no payload should be impossible. If it happens, fail loudly here
          // rather than storing `undefined` and failing mysteriously three screens later.
          throw new Error('Login succeeded but returned no data.');
        }
        return auth;
      }),
      tap((auth) => {
        this.storage.save(auth.accessToken, auth.refreshToken, auth.accessTokenExpiresAtUtc, auth.user, remember);
        this.currentUser.set(auth.user);
      }),
      map((auth) => auth.user),
    );
  }

  /**
   * Exchanges the refresh token for a new pair. The presented token is burned server-side.
   *
   * Called by the HTTP interceptor on a 401, never by a component.
   */
  refresh(): Observable<string> {
    const refreshToken = this.storage.refreshToken;

    if (!refreshToken) {
      return throwError(() => new Error('No refresh token.'));
    }

    return this.http.post<ApiResponse<AuthResponse>>(`${this.api}/refresh`, { refreshToken }).pipe(
      map((response) => {
        const auth = response.data;
        if (!auth) {
          throw new Error('Refresh succeeded but returned no data.');
        }
        return auth;
      }),
      tap((auth) => {
        // update(), not save(): a refresh must not silently promote a tab-scoped session into a
        // persistent one, nor demote a remembered session into a tab-scoped one.
        this.storage.update(auth.accessToken, auth.refreshToken, auth.accessTokenExpiresAtUtc, auth.user);
        this.currentUser.set(auth.user);
      }),
      map((auth) => auth.accessToken),
      catchError((error) => {
        // The refresh token is dead: expired, revoked, or replayed. There is no recovery
        // path that does not involve the password. Clear local state and bounce to login.
        this.clearAndRedirect();
        return throwError(() => error);
      }),
    );
  }

  /**
   * Revokes the refresh token server-side, then clears local state.
   *
   * The local clear happens whether or not the server call succeeds. A user who clicks
   * "sign out" on a flaky connection must not remain signed in on this device; the token
   * will expire on its own within a week regardless.
   */
  logout(): void {
    const refreshToken = this.storage.refreshToken;

    if (refreshToken) {
      this.http.post<ApiResponse>(`${this.api}/logout`, { refreshToken }).subscribe({
        next: () => this.clearAndRedirect(),
        error: () => this.clearAndRedirect(),
      });
      return;
    }

    this.clearAndRedirect();
  }

  private clearAndRedirect(): void {
    this.storage.clear();
    this.currentUser.set(null);
    void this.router.navigate(['/login']);
  }
}
