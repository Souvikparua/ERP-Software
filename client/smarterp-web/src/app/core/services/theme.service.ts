import { DOCUMENT } from '@angular/common';
import { Injectable, inject, signal } from '@angular/core';

export type ThemeMode = 'light' | 'dark' | 'system';

/**
 * Drives `data-theme` on `<html>`, which every token in tokens.css resolves against.
 *
 * `system` is not the same as `light`. It means "follow prefers-color-scheme", so a user whose
 * OS switches to dark at sunset gets a dark ERP without ever having chosen one. Collapsing the
 * two would make that impossible to express - which is why UiTheme on the server has three
 * members too.
 */
@Injectable({ providedIn: 'root' })
export class ThemeService {
  private static readonly STORAGE_KEY = 'smarterp.theme';

  private readonly document = inject(DOCUMENT);
  private readonly media = window.matchMedia('(prefers-color-scheme: dark)');

  private readonly modeSignal = signal<ThemeMode>(this.readStoredMode());

  /** What the user chose: light, dark, or system. */
  readonly mode = this.modeSignal.asReadonly();

  /** What is actually rendered right now. `system` resolves to one or the other. */
  readonly resolved = signal<'light' | 'dark'>('light');

  constructor() {
    this.apply(this.modeSignal());

    // Follow the OS while the user is on `system`, and stop following the moment they pick
    // an explicit theme. Without the guard, an OS change at sunset would silently override
    // a deliberate choice.
    this.media.addEventListener('change', () => {
      if (this.modeSignal() === 'system') {
        this.apply('system');
      }
    });
  }

  set(mode: ThemeMode): void {
    this.modeSignal.set(mode);
    localStorage.setItem(ThemeService.STORAGE_KEY, mode);
    this.apply(mode);
  }

  /** Cycles light -> dark -> light. `system` resolves first, so the toggle always flips. */
  toggle(): void {
    this.set(this.resolved() === 'dark' ? 'light' : 'dark');
  }

  private apply(mode: ThemeMode): void {
    const effective = mode === 'system' ? (this.media.matches ? 'dark' : 'light') : mode;

    this.document.documentElement.setAttribute('data-theme', effective);
    this.resolved.set(effective);
  }

  private readStoredMode(): ThemeMode {
    const stored = localStorage.getItem(ThemeService.STORAGE_KEY);
    return stored === 'light' || stored === 'dark' || stored === 'system' ? stored : 'system';
  }
}
