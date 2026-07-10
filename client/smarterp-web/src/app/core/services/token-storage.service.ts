import { Injectable } from '@angular/core';
import { AuthenticatedUser } from '../models/auth.models';

/**
 * Persists the token pair and the cached user.
 *
 * ## "Remember me" is not decoration
 *
 * Checked, the session lives in `localStorage` and survives closing the browser.
 * Unchecked, it lives in `sessionStorage` and dies with the tab - which is what a user on a
 * shared or public machine is asking for when they leave the box empty. A checkbox that changes
 * nothing is worse than no checkbox: it promises a security property it does not deliver.
 *
 * Reads check `localStorage` first, then `sessionStorage`; writes go to exactly one of them and
 * clear the other, so the two can never disagree about who is signed in.
 *
 * ## Why localStorage at all, and what it costs
 *
 * Anything in `localStorage` is readable by any JavaScript on the origin, so a successful XSS
 * steals the refresh token. The alternative - an httpOnly, SameSite=Strict cookie - is immune to
 * that and is what this should become before production. It needs the server to set the cookie and
 * a CSRF token alongside it: a change to Identity, not to this file.
 *
 * The mitigations already in place, which make the trade survivable:
 *
 *  - a strict CSP with `script-src 'self'` (nginx/security-headers.conf), so injected inline
 *    script does not execute
 *  - refresh tokens are single-use and rotated on every refresh
 *  - replaying a rotated token revokes the whole descendant chain AND every active session, so a
 *    stolen token is worth exactly one use before it burns both the attacker and the victim
 *  - access tokens live 15 minutes and cannot be extended without the refresh token
 *
 * Do not "fix" this by holding the token in memory only. A page reload would then sign the user
 * out, and they will simply keep one tab open forever instead - which is strictly worse.
 */
@Injectable({ providedIn: 'root' })
export class TokenStorageService {
  private static readonly ACCESS_TOKEN = 'smarterp.accessToken';
  private static readonly REFRESH_TOKEN = 'smarterp.refreshToken';
  private static readonly USER = 'smarterp.user';
  private static readonly EXPIRES_AT = 'smarterp.accessTokenExpiresAtUtc';

  private static readonly KEYS = [
    TokenStorageService.ACCESS_TOKEN,
    TokenStorageService.REFRESH_TOKEN,
    TokenStorageService.USER,
    TokenStorageService.EXPIRES_AT,
  ];

  get accessToken(): string | null {
    return this.read(TokenStorageService.ACCESS_TOKEN);
  }

  get refreshToken(): string | null {
    return this.read(TokenStorageService.REFRESH_TOKEN);
  }

  get user(): AuthenticatedUser | null {
    const raw = this.read(TokenStorageService.USER);
    if (!raw) {
      return null;
    }

    try {
      return JSON.parse(raw) as AuthenticatedUser;
    } catch {
      // Corrupted by a half-written write or a schema change. Treat as signed out rather than
      // crashing the shell on boot.
      this.clear();
      return null;
    }
  }

  /**
   * True when the access token is past its expiry, with a margin.
   *
   * The margin matters: a token expiring in 200ms passes a naive check, gets attached to a
   * request, and comes back 401 after the network hop. Treating it as already expired sends the
   * caller down the refresh path instead.
   */
  isAccessTokenExpired(marginSeconds = 30): boolean {
    const expiresAt = this.read(TokenStorageService.EXPIRES_AT);
    if (!expiresAt) {
      return true;
    }

    const expiryMs = Date.parse(expiresAt);
    return Number.isNaN(expiryMs) || Date.now() >= expiryMs - marginSeconds * 1000;
  }

  /**
   * @param remember When false the session is confined to `sessionStorage` and dies with the tab.
   */
  save(
    accessToken: string,
    refreshToken: string,
    expiresAtUtc: string,
    user: AuthenticatedUser,
    remember: boolean,
  ): void {
    const target = remember ? localStorage : sessionStorage;
    const other = remember ? sessionStorage : localStorage;

    // Clear the store we are NOT writing to. Otherwise a user who signs in with "remember me",
    // signs out, and signs back in without it leaves a stale localStorage entry that `read()`
    // would find first - silently restoring the long-lived session they just declined.
    TokenStorageService.KEYS.forEach((key) => other.removeItem(key));

    target.setItem(TokenStorageService.ACCESS_TOKEN, accessToken);
    target.setItem(TokenStorageService.REFRESH_TOKEN, refreshToken);
    target.setItem(TokenStorageService.EXPIRES_AT, expiresAtUtc);
    target.setItem(TokenStorageService.USER, JSON.stringify(user));
  }

  /**
   * Rewrites the current session into whichever store already holds it.
   * Used by the refresh flow, which must not change the user's remember-me choice.
   */
  update(accessToken: string, refreshToken: string, expiresAtUtc: string, user: AuthenticatedUser): void {
    const persistent = localStorage.getItem(TokenStorageService.ACCESS_TOKEN) !== null;
    this.save(accessToken, refreshToken, expiresAtUtc, user, persistent);
  }

  clear(): void {
    TokenStorageService.KEYS.forEach((key) => {
      localStorage.removeItem(key);
      sessionStorage.removeItem(key);
    });
  }

  /** localStorage wins: a "remember me" session outlives a tab-scoped one. */
  private read(key: string): string | null {
    return localStorage.getItem(key) ?? sessionStorage.getItem(key);
  }
}
