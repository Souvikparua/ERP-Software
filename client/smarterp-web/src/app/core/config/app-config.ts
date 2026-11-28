/**
 * Runtime configuration, read from `window.__SMARTERP_CONFIG__`.
 *
 * That object is written by `docker-entrypoint.sh` into `/assets/config.js` on every
 * container start, and `index.html` loads it before the Angular bundle.
 *
 * The API base URL is deliberately NOT compiled into the bundle. If it were, the image
 * built for dev would not be the image shipped to production, and whatever was tested is
 * not whatever was deployed. One artefact, configured at run time.
 *
 * Under `ng serve` the script tag 404s harmlessly, the global is undefined, and we fall back
 * to a same-origin empty base - `proxy.conf.json` forwards `/api` to the gateway on :5000.
 */

interface SmartErpRuntimeConfig {
  apiBaseUrl: string;
  environment: string;
  /**
   * Demo mode. When true, demoInterceptor answers every /api call from canned data so the
   * whole UI is clickable with NO backend - this is what the GitHub Pages build ships, so the
   * frontend can be shown live. It is never set by the Docker build, which talks to real
   * services. See .github/workflows/pages.yml and core/interceptors/demo.interceptor.ts.
   */
  demo?: boolean;
}

declare global {
  interface Window {
    __SMARTERP_CONFIG__?: SmartErpRuntimeConfig;
  }
}

const runtime = window.__SMARTERP_CONFIG__;

export const appConfig = {
  /**
   * Empty string under `ng serve`, so requests go to `/api/...` on the dev-server origin
   * and get proxied. In Docker it is the gateway origin the browser can actually reach
   * (`http://localhost:5000`), never the in-network name `http://gateway:8080`.
   */
  apiBaseUrl: runtime?.apiBaseUrl ?? '',

  environment: runtime?.environment ?? 'Development',

  /** True only in the no-backend GitHub Pages build. */
  demo: runtime?.demo ?? false,

  get isProduction(): boolean {
    return this.environment === 'Production';
  },

  /** Every figure in this ERP is Indian-grouped: ₹25,60,000, not ₹2,560,000. */
  locale: 'en-IN',
  currency: 'INR',
} as const;
