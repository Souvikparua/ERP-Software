<div align="center">

# SmartERP

**A microservices ERP built with .NET 8, Angular 20, SQL Server and RabbitMQ.**

Seven bounded contexts behind a YARP gateway, each internally Clean Architecture,
communicating over a transactional outbox.

[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4)](https://dotnet.microsoft.com/)
[![Angular](https://img.shields.io/badge/Angular-20.3%20LTS-DD0031)](https://angular.dev/)
[![SQL Server](https://img.shields.io/badge/SQL%20Server-2022-CC2927)](https://www.microsoft.com/sql-server)
[![RabbitMQ](https://img.shields.io/badge/RabbitMQ-3.13-FF6600)](https://www.rabbitmq.com/)
[![Docker](https://img.shields.io/badge/Docker-Compose-2496ED)](https://docs.docker.com/compose/)

</div>

---

## Status

This is a work in progress, and the table says what actually works rather than what is planned.

| Component | State |
| --- | --- |
| **Identity** | **Complete.** Login, refresh with rotation + replay detection, logout, change password, lockout, users & roles |
| **Gateway** (YARP) | **Complete.** Edge JWT validation, CORS, rate limiting, correlation ids |
| **Web** (Angular 20) | **Login, layout shell, dashboard, Users & Roles.** Dashboard figures are sample data behind a visible banner |
| Building blocks | `Common`, `Contracts`, `EventBus` (MassTransit + outbox), `Exporting` |
| HR, Inventory, Sales, Purchase, Finance, Reporting | Project skeletons. **Not in `docker-compose.yml`** — six containers serving an empty Swagger page would be theatre |

<div align="center">
  <img src="docs/screenshots/01-login.png" alt="SmartERP sign-in" width="49%">
  <img src="docs/screenshots/02-dashboard-light.png" alt="SmartERP dashboard" width="49%">
</div>

More in [`docs/screenshots/`](docs/screenshots/). They are **generated** by the browser test that
asserts each page is correct, not pasted in by hand — a screenshot nobody regenerates is a
screenshot that quietly lies.

---

## Architecture

Dependencies point inward, per service. `Domain ← Application ← Infrastructure ← Api`. The API is
the composition root and the only project that knows SQL Server exists.

```
Angular 20 SPA
      │  one origin; it only ever talks to the gateway
      ▼
SmartERP.Gateway ── YARP ── validates the JWT once at the edge
      │
      ├──► Identity      auth.*         ┐
      ├──► HR            hr.*           │  one Erp database
      ├──► Inventory     inventory.*    │  one schema per
      ├──► Sales         sales.*        │  bounded context
      ├──► Purchase      purchase.*     │
      ├──► Finance       finance.*      │
      └──► Reporting     reporting.*    ┘
                 ▲
                 └── RabbitMQ ── integration events + per-schema transactional outbox
```

Services never query each other's schema. Where one needs data another owns, it stores the
foreign id plus a **denormalised snapshot**, kept fresh by integration events. An invoice keeps the
customer's name *as it was when invoiced* — which is what an auditor wants, and what a join could
never give.

Read [`docs/RUNNING.md`](docs/RUNNING.md) to run it and [`docs/UI-DESIGN.md`](docs/UI-DESIGN.md) for
the design system.

---

## Quick start

Requires **Docker Desktop** and a local **SQL Server** instance with an empty database named `Erp`.
There is no SQL Server container.

```powershell
# once, elevated: enable TCP/IP + Mixed Mode auth and create the app login
Start-Process powershell -Verb RunAs -ArgumentList `
  '-File','build\host\enable-sql-for-docker.ps1','-DbPassword','<a strong password>'

cp .env.example .env     # then replace every CHANGE_ME
docker compose up --build
```

| | |
| --- | --- |
| Web | <http://localhost:8080> |
| Gateway | <http://localhost:5000> |
| Identity Swagger | <http://localhost:5001/swagger> |
| RabbitMQ | <http://localhost:15672> |

Sign in as `admin` / `SmartERP@2026`. Five demo accounts, one per role, created **only** when
`ASPNETCORE_ENVIRONMENT=Development`.

Sign in as `employee` instead: the sidebar loses **Users & Roles**, typing `/users` bounces you
back, and the API returns **403**. Three layers, and only the last is a security control.

---

## Decisions worth reading

Two dependencies named in the original brief could not be used as named, and one architectural
choice was reversed. Each has an ADR.

| ADR | Decision |
| --- | --- |
| [ADR-001](docs/adr/ADR-001-mapping-library.md) | **Riok.Mapperly, not AutoMapper.** No AutoMapper version is both patched and permissively licensed: `< 15.1.1` carries a high-severity DoS advisory, `>= 15.1.1` is RPL-1.5 reciprocal copyleft |
| [ADR-002](docs/adr/ADR-002-angular-version.md) | **Angular 20.3 LTS, not Angular 18.** Angular 18 is end-of-life and will never be patched — every advisory against it lists no fixed version, and two of them are DoS bugs in the `currency` and `date` pipes this dashboard uses on every screen |
| [ADR-003](docs/adr/ADR-003-single-database-schema-per-service.md) | **One `Erp` database, schema per service.** Reverses database-per-service at the owner's instruction. Records exactly what was traded away: nothing now prevents a cross-schema join, and the first one written makes the services undeployable apart |

---

## Verification

Nothing here is asserted. Every claim below is produced by a script in [`build/probes/`](build/probes/).

| Gate | What it proves |
| --- | --- |
| `contrast-check.ps1` | **55/55** colour pairs clear WCAG 2.1 AA. The palette read off the design failed 6 of 23 on the first run |
| `OutboxRollback` | A rolled-back transaction publishes **nothing**, and a committed one always publishes. Run against real SQL Server and real RabbitMQ |
| `auth-flow.ps1` | 23 checks: refresh rotation, **replay detection revoking the descendant chain**, lockout, no user enumeration, rate limiting |
| `ui-smoke.mjs` | Drives the real SPA in real Chrome over the DevTools Protocol. Fails on any console error or CSP violation. Also writes the screenshots |
| `secret-scan.ps1` | Value scan + pattern scan, with a self-test. Verified against history: it would have blocked the commit that leaked a credential |

```
PASS - all 55 gated pairs meet their threshold (2 exempt).
PASS - the outbox is transactional.
ALL CHECKS PASSED          (auth-flow, 23 checks)
ALL UI CHECKS PASSED       (ui-smoke, 19 checks)
SELF-TEST PASSED           (secret-scan, 6 fixtures)
```

### A few things those probes caught

- **`SimulateVerification()` did not prevent user enumeration.** It equalises the BCrypt cost, but
  the known-user path also writes `FailedLoginAttempts` to the database. Measured: **503 ms vs
  267 ms** — a usable oracle. Both failure paths now pad to a fixed floor: **767 ms vs 769 ms**.
- **The dashboard rendered `₹2,560,000`.** `LOCALE_ID: 'en-IN'` alone does nothing; Angular bundles
  only `en-US` locale data and the `currency` pipe falls back **silently**. Right digits, wrong
  commas, no error.
- **A CSP violation was voiding the entire Material theme.** Angular's `inlineCritical` defers the
  stylesheet with an inline `onload` handler that `script-src 'self'` blocks, so the link is never
  promoted. The page still looked plausible.
- **nginx silently dropped every security header.** `add_header` is not inherited by any `location`
  that declares its own.
- **The schema was named `identity`** — a reserved T-SQL keyword. EF always brackets identifiers and
  would never have noticed; every human writing a report query would.

---

## Repository layout

```
building-blocks/     Common, Contracts, EventBus, Exporting
gateway/             SmartERP.Gateway (YARP)
services/<ctx>/      Domain / Application / Infrastructure / Api  per bounded context
client/smarterp-web/ Angular 20 SPA
build/probes/        verification harnesses; they gate CI, not decorate it
build/host/          one-time SQL Server setup, and its rollback
docs/adr/            architecture decision records
```

Project files are generated by `build/generate-csproj.ps1`. Thirty-four near-identical `.csproj`
files drift otherwise.

---

## Licence

Not yet chosen. Until one is added, all rights are reserved by the repository owner.
