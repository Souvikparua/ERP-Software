import { Injectable } from '@angular/core';
import { AuthenticatedUser } from '../models/auth.models';

/**
 * Persists the token pair and the cached user across page reloads.
 *
 * ## Why localStorage, and what it costs
 *
 * `localStorage` is readable by any JavaScript on the origin, so a successful XSS steals the
 * refresh token. The alternative - an httpOnly, SameSite=Strict cookie - is immune to that and
 * is what this should become before production. It needs the server to set the cookie and a
 * CSRF token alongside, which is a change to Identity, not to this file.
 *
 * The mitigations that are already in place, and that make the trade survivable:
 *
 *  - a strict CSP with `script-src 'self'` (nginx.conf), so injected inline script does not run
 *  - refresh tokens are single-use and rotated on every refresh
 *  - replaying a rotated token revokes the entire descendant chain AND every active session,
 *    so a stolen token is worth one use before it burns both the attacker and the victim
 *  - access tokens live 15 minutes and cannot be extended without the refresh token
 *
 * Tracked in docs/RUNNING.md. Do not "fix" this by moving the token to memory only: a page
 * reload then logs the user out, and they will simply keep a tab open forever instead.
 */
@Injectable({ providedIn: 'root' })
export class TokenStorageService {
  private static readonly ACCESS_TOKEN = 'smarterp.accessToken';
  private static readonly REFRESH_TOKEN = 'smarterp.refreshToken';
  private static readonly USER = 'smarterp.user';
  private static readonly EXPIRES_AT = 'smarterp.accessTokenExpiresAtUtc';

  get accessToken(): string | null {
    return localStorage.getItem(TokenStorageService.ACCESS_TOKEN);
  }

  get refreshToken(): string | null {
    return localStorage.getItem(TokenStorageService.REFRESH_TOKEN);
  }

  get user(): AuthenticatedUser | null {
    const raw = localStorage.getItem(TokenStorageService.USER);
    if (!raw) {
      return null;
    }

    try {
      return JSON.parse(raw) as AuthenticatedUser;
    } catch {
      // Corrupted by a half-written write or a schema change. Treat as signed out rather
      // than crashing the shell on boot.
      this.clear();
      return null;
    }
  }

  /**
   * True when the access token is past its expiry, with a small margin.
   *
   * The margin matters: a token that expires in 200ms passes a naive check, is attached to a
   * request, and comes back 401 after the network hop. Treating it as already expired sends
   * the caller down the refresh path instead.
   */
  isAccessTokenExpired(marginSeconds = 30): boolean {
    const expiresAt = localStorage.getItem(TokenStorageService.EXPIRES_AT);
    if (!expiresAt) {
      return true;
    }

    const expiryMs = Date.parse(expiresAt);
    if (Number.isNaN(expiryMs)) {
      return true;
    }

    return Date.now() >= expiryMs - marginSeconds * 1000;
  }

  save(accessToken: string, refreshToken: string, expiresAtUtc: string, user: AuthenticatedUser): void {
    localStorage.setItem(TokenStorageService.ACCESS_TOKEN, accessToken);
    localStorage.setItem(TokenStorageService.REFRESH_TOKEN, refreshToken);
    localStorage.setItem(TokenStorageService.EXPIRES_AT, expiresAtUtc);
    localStorage.setItem(TokenStorageService.USER, JSON.stringify(user));
  }

  clear(): void {
    localStorage.removeItem(TokenStorageService.ACCESS_TOKEN);
    localStorage.removeItem(TokenStorageService.REFRESH_TOKEN);
    localStorage.removeItem(TokenStorageService.EXPIRES_AT);
    localStorage.removeItem(TokenStorageService.USER);
  }
}
