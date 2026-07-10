# ADR-002 — Frontend targets Angular 20.3 LTS, not Angular 18

- **Status:** Accepted
- **Date:** 2026-07-10
- **Deciders:** Solution architect, project owner
- **Supersedes:** the `Angular 18` line in the original technology spec

## Context

The original specification named **Angular 18**. The Angular 18 line is **end of life and will never
be patched**. Every advisory filed against it lists no fixed version.

Confirmed against the GitHub Advisory API (`GET /advisories?ecosystem=npm&affects=@angular/core`).
The `patched` column is empty for every `<= 18.2.14` row, and `18.2.14` is the final 18.x release:

| Advisory | Severity | Vulnerable | Patched |
| --- | --- | --- | --- |
| GHSA-g93w-mfhg-p222 | high | `>=17.0.0, <=18.2.14` | *(none)* |
| GHSA-prjf-86w9-mfqv | high | `<=18.2.14` | *(none)* |
| GHSA-jrmj-c5cx-3cw6 | high | `<=18.2.14` | *(none)* |
| GHSA-v4hv-rgfq-gp49 | high | `<=18.2.14` | *(none)* |
| GHSA-p3vc-36g9-x9gr | high | `<=18.2.14` | *(none)* |
| GHSA-q6f4-qqrg-jv6x | high | `<=18.2.14` | *(none)* |
| GHSA-f3m7-gqxr-g87x | medium | `<=18.2.14` | *(none)* |
| GHSA-692r-grfm-v8x7 | medium | `<=18.2.14` | *(none)* |

Two of these land directly on SmartERP's critical path:

- **GHSA-p3vc-36g9-x9gr** — DoS via OOM in number formatting (`digitsInfo`). That is the `currency`
  pipe, used on every KPI card and every money column to render `₹25,60,000`.
- **GHSA-48r7-hpm6-gfxm** — DoS via OOM in `formatDate`. That is the `date` pipe, used on every
  `dd/MM/yyyy` in the application.

The remaining highs are **XSS sanitizer bypasses** (i18n attribute bindings, unsanitized SVG script
attributes, SVG animation / MathML attributes, template and attribute namespace bypass, dynamic
component namespace bypass) in an application that renders user-entered customer names, product names,
vendor addresses and expense descriptions.

**Angular 19 is also dead-ended.** Three high-severity advisories list `<= 19.2.25` as vulnerable, and
`19.2.25` is the final 19.x release.

## Decision

Target **Angular 20.3.26** (`v20-lts`), with a `^20.3.26` version floor in `package.json`.

All advisories affecting the 20.x line are patched at or below `20.3.25`:

```
GHSA-rgjc-h3x7-9mwg  hydration DOM clobbering  -> 20.3.25
GHSA-48r7-hpm6-gfxm  formatDate DoS            -> 20.3.25
GHSA-39pv-4j6c-2g6v  weak 32-bit cache key     -> 20.3.25
GHSA-58w9-8g37-x9v5  two-way binding bypass    -> 20.3.25
GHSA-p3vc-36g9-x9gr  digitsInfo DoS            -> 20.3.22
GHSA-q6f4-qqrg-jv6x  transfer-cache leak       -> 20.3.22
GHSA-g93w-mfhg-p222  i18n XSS                  -> 20.3.18
GHSA-jrmj-c5cx-3cw6  SVG script attr XSS       -> 20.3.16
GHSA-v4hv-rgfq-gp49  SVG animation XSS         -> 20.3.15
GHSA-58c5-g7wp-6w37  XSRF token leakage        -> 20.3.14
```

`npm audit` and `npm audit --omit=dev` both report **0 vulnerabilities**.

### Why not the caret the CLI scaffolds

`ng new` writes `"@angular/core": "^20.3.0"`. `20.3.0` is vulnerable to all of the above. The caret
normally resolves to the newest 20.x, but a stale `package-lock.json`, an `--prefer-offline` install,
or a private registry mirror lagging behind can resolve *below* the patch line without any warning.

The floor is therefore raised to `^20.3.26`. The caret still permits forward patches within 20.x.

### Why not Angular 21 or 22

- **21.2.18** (`v21-lts`) is equally clean and has a longer support runway. Rejected only because 20.3
  is one major closer to the specified 18, minimising drift from the brief. A later bump to 21 is a
  routine `ng update`.
- **22.0.6** (`latest`) is outside the LTS window and would put the project on the upgrade treadmill
  for no benefit here.

## Consequences

### Positive

- Zero known vulnerabilities, in a system holding payroll and financial data.
- Standalone components are the default — which this project wanted regardless.
- The `@if` / `@for` built-in control flow, signals, and the modern `provideHttpClient` /
  `provideRouter` DI story are all stable rather than experimental.
- Still LTS, so security patches continue to arrive.

### Negative

- **Angular Material 20 uses the M3 theming API.** Design tokens integrate through `mat.theme()` and
  `mat.*-overrides()` rather than the removed `mat.define-light-theme()`. `client/smarterp-web/src/styles/tokens.css`
  is unaffected — it is plain CSS custom properties — but the Material theme file that consumes it is
  written against M3.
- **File naming changed.** Angular 20 scaffolds `app.ts` / `app.html` / `app.scss`, dropping the
  `.component` infix. Components are generated as `dashboard.ts`, not `dashboard.component.ts`.
- Node engine requires `^20.19.0 || ^22.12.0 || >=24.0.0`. The development machine runs Node 22.20.0,
  which satisfies it. Angular 18 accepted `>=22.0.0`, so a machine on Node 22.0–22.11 would need an
  upgrade.
- Any Angular 18 tutorial code (`NgModule`-based bootstrapping, `HttpClientModule`) needs the standalone
  equivalent. This is a documentation concern, not a functional one.

## Follow-up

`npm run audit:prod` is wired into `package.json` and should gate CI alongside
`build/probes/contrast-check.ps1`. A dependency that was clean on the day it was chosen is not
permanently clean — this decision has a shelf life, and the gate is what notices when it expires.
