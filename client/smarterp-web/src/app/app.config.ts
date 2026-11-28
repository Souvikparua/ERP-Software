import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import {
  ApplicationConfig,
  DEFAULT_CURRENCY_CODE,
  LOCALE_ID,
  provideBrowserGlobalErrorListeners,
  provideZoneChangeDetection,
} from '@angular/core';
import { provideAnimationsAsync } from '@angular/platform-browser/animations/async';
import { provideRouter, withComponentInputBinding, withInMemoryScrolling } from '@angular/router';
import { appConfig as runtimeConfig } from './core/config/app-config';
import { authInterceptor } from './core/interceptors/auth.interceptor';
import { demoInterceptor } from './core/interceptors/demo.interceptor';
import { errorInterceptor } from './core/interceptors/error.interceptor';
import { routes } from './app.routes';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideZoneChangeDetection({ eventCoalescing: true }),

    provideRouter(
      routes,
      withComponentInputBinding(),
      // A forward navigation lands at the top of the new page; a back-button navigation
      // restores where the user left off.
      withInMemoryScrolling({ scrollPositionRestoration: 'enabled', anchorScrolling: 'enabled' }),
    ),

    provideAnimationsAsync(),

    provideHttpClient(
      withFetch(),
      // Order matters. demoInterceptor runs first: in the no-backend Pages build it answers
      // /api calls from canned data and short-circuits the rest of the chain; in every real
      // build appConfig.demo is false and it passes straight through. authInterceptor then runs
      // first on the way OUT (attaching the bearer token) and therefore last on the way BACK -
      // it sees a 401 and starts a refresh before errorInterceptor would toast it. errorInterceptor
      // stays silent on 401 for the same reason.
      withInterceptors([demoInterceptor, authInterceptor, errorInterceptor]),
    ),

    // -----------------------------------------------------------------------------------
    // en-IN, so the currency pipe renders ₹25,60,000 (lakh grouping) and not ₹2,560,000.
    //
    // This provider on its own does NOT achieve that. Angular bundles only en-US locale data;
    // without `registerLocaleData(localeEnIn)` in main.ts the pipes silently fall back to
    // en-US grouping. Both halves are required, and the failure mode of forgetting one is a
    // plausible-looking wrong number rather than an error. See the comment in main.ts.
    // -----------------------------------------------------------------------------------
    { provide: LOCALE_ID, useValue: runtimeConfig.locale },
    { provide: DEFAULT_CURRENCY_CODE, useValue: runtimeConfig.currency },
  ],
};
