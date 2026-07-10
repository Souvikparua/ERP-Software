# Running SmartERP

## What exists today

Be clear about the state of the build before you start it. SmartERP is **not** finished.

| Component | Status |
| --- | --- |
| `SmartERP.Common`, `Contracts`, `EventBus`, `Exporting` | building blocks complete |
| **Identity** service | **complete and runnable** — login, refresh with rotation + replay detection, logout, change password, users list |
| **Gateway** (YARP) | routes Identity, validates JWT at the edge, rate-limits `/api/auth/*` |
| **Web** (Angular 20) | **login, layout shell, dashboard, Users & Roles.** Dashboard figures are sample data behind a visible banner; Users & Roles is backed by the real API |
| HR, Inventory, Sales, Purchase, Finance, Reporting | project skeletons only. **Not in `docker-compose.yml`** — six containers serving an empty Swagger page would be theatre |

Services join Compose as their modules land.

### The frontend

Open <http://localhost:8080> and sign in. See [screenshots](screenshots/).

| Screen | Backed by |
| --- | --- |
| Login | real `POST /api/auth/login` through the gateway |
| Dashboard | **sample data**, behind a banner that says so. The eight cards span five services that do not exist yet |
| Users & Roles | real `GET /api/users`, Admin only |
| Theme toggle | persisted per device; `system` follows `prefers-color-scheme` |

Sign in as `employee` and the sidebar loses **Users & Roles**, typing `/users` bounces you back to
the dashboard, and the API returns **403**. Three layers, and only the last is a security control.

The greyed sidebar entries (HR, Inventory, Sales…) are rendered on purpose rather than hidden. They
show what the product will be, and cannot 404.

---

## Prerequisites

| | Minimum | Verified on |
| --- | --- | --- |
| Docker Desktop | 24 | 29.2.1 |
| Docker Compose | v2 | v5.0.2 |
| **SQL Server** | 2019 | **2022 Express, `DESKTOP-G1CLSFT\SQLEXPRESS`** |
| Free RAM | 2 GB | no SQL Server container any more |

**There is no SQL Server container.** SmartERP targets your existing instance and the `Erp`
database. See [ADR-003](adr/ADR-003-single-database-schema-per-service.md).

---

## One-time host setup

A Linux container cannot present a Windows identity, and SQL Server Express ships with TCP/IP
disabled. Once, from an **elevated** PowerShell:

```powershell
Start-Process powershell -Verb RunAs -ArgumentList `
  '-File','build\host\enable-sql-for-docker.ps1','-DbPassword','<a strong password>'
```

| What it changes | From | To |
| --- | --- | --- |
| TCP/IP protocol | off | on |
| TCP port | dynamic | **1433**, static |
| Authentication | Windows only | Mixed Mode |
| Login | — | `smarterp_app`, `db_owner` on **`Erp` only** |
| Firewall | — | **nothing.** Docker reaches the host over loopback; the script *asserts* SQL is not LAN-reachable rather than opening a port |

`sa` stays disabled. The login is not `sysadmin` and cannot see your other databases.

**It restarts `MSSQL$SQLEXPRESS`**, which drops every connection to every database on the
instance. Close SSMS first. Nothing is lost — it is a restart, not a reset.

The original registry values are saved once to `build/host/sql-config-backup.json` and never
re-captured, so re-running the script cannot destroy the record. To undo everything:

```powershell
Start-Process powershell -Verb RunAs -ArgumentList '-File','build\host\rollback-sql-for-docker.ps1'
```

---

## Start it

```bash
cp .env.example .env
```

Then **edit `.env`**. `docker-compose.yml` uses `${VAR:?message}` for every secret, so a missing
value stops the stack with a named error rather than starting a service with an empty signing key.
`SQLSERVER_PASSWORD` must match the `-DbPassword` you gave the script above.

Generate a real JWT key — it must be at least 32 bytes or `JwtOptions.Validate` refuses to boot:

```bash
openssl rand -base64 48
```

```powershell
[Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(48))
```

Then:

```bash
docker compose up --build
```

Identity applies its EF migrations on startup (Development only) and creates the `auth` schema
inside `Erp`. It touches nothing outside that schema.

| | URL |
| --- | --- |
| Gateway (the only origin the SPA uses) | <http://localhost:5000> |
| Identity Swagger | <http://localhost:5001/swagger> |
| Web | <http://localhost:8080> |
| RabbitMQ management | <http://localhost:15672> |

---

## Demo credentials

Created **only** when `ASPNETCORE_ENVIRONMENT=Development`. `IdentityDbSeeder` logs a warning and
creates nothing anywhere else — a production database that ships with a known `admin` account is the
most reliable way to be compromised.

All five share the password in `SEED_DEMO_PASSWORD` (`SmartERP@2026` in `.env.example`).

| Username | Roles | Sees |
| --- | --- | --- |
| `admin` | Admin, Employee | everything |
| `hr.manager` | HR, Employee | employees, departments, leave, attendance |
| `sales.exec` | Sales, Employee | customers, quotations, orders, invoices |
| `inventory.officer` | Inventory, Employee | products, stock, purchase orders |
| `employee` | Employee | own profile, own attendance, own leave |

The role split is worth using. Log in as `employee` and `GET /api/users` returns **403**, because
`UsersController` is guarded by `ErpPolicies.CanManageUsers`.

---

## Prove it works

```bash
# 1. Log in through the gateway
curl -s -X POST http://localhost:5000/api/auth/login \
  -H 'Content-Type: application/json' \
  -d '{"userNameOrEmail":"admin","password":"SmartERP@2026"}'
```

```jsonc
{
  "success": true,
  "message": "Signed in successfully.",
  "data": {
    "accessToken": "eyJhbGciOiJIUzI1NiIs...",
    "accessTokenExpiresAtUtc": "2026-07-10T03:15:00Z",
    "refreshToken": "3sK9x...",
    "refreshTokenExpiresAtUtc": "2026-07-17T03:00:00Z",
    "user": { "userName": "admin", "roles": ["Admin", "Employee"] }
  }
}
```

```bash
# 2. Call a protected endpoint
TOKEN=<accessToken>
curl -s http://localhost:5000/api/users -H "Authorization: Bearer $TOKEN"

# 3. Refresh. The presented token is BURNED and a new pair issued.
curl -s -X POST http://localhost:5000/api/auth/refresh \
  -H 'Content-Type: application/json' \
  -d '{"refreshToken":"<refreshToken>"}'

# 4. Replay the SAME refresh token. It was already rotated, so this is either a client
#    retrying a lost response or an attacker with a stolen token. The server cannot tell,
#    so it assumes theft: the whole descendant chain and every active session are revoked.
curl -s -X POST http://localhost:5000/api/auth/refresh \
  -H 'Content-Type: application/json' \
  -d '{"refreshToken":"<the same one again>"}'
```

The replay returns `422` with `REFRESH_TOKEN_REPLAYED`, and the Identity log carries:

```
REFRESH TOKEN REPLAY for user <id>. Revoked N descendant token(s) and all active sessions.
```

Both the attacker and the real user must sign in again. Annoying once; catastrophic never.

---

## Things that will bite you

**`identity` cannot reach SQL Server.** Three usual causes, in order of likelihood:

1. `enable-sql-for-docker.ps1` was never run, so TCP/IP is off. From the host,
   `sqlcmd -S tcp:localhost,1433 -U smarterp_app -P <pw> -d Erp -C` proves it either way.
2. `SQLSERVER_HOST` is `localhost` instead of `host.docker.internal`. Inside a container,
   `localhost` is the container.
3. The password contains a `;` or `=`. Either terminates a connection-string keyword, and the
   error you get names the wrong thing entirely.

**`Login failed for user 'smarterp_app'`, and the password is right.** Mixed Mode was enabled but
`MSSQL$SQLEXPRESS` was never restarted. `LoginMode` is read once at service start.

**The gateway 401s everything.** `JWT_SIGNING_KEY` must be byte-identical in the `identity` and
`gateway` services. Compose passes the same `${JWT_SIGNING_KEY}` to both; if you override one by
hand, tokens signed by Identity fail validation at the edge with no useful message.

**`docker compose down -v` no longer wipes the database.** The data lives on your SQL Server, not
in a container volume. `-v` now only drops RabbitMQ's queues and the log volume. To reset the
application data:

```sql
-- from sqlcmd / SSMS, against Erp
DROP TABLE auth.UserRoles, auth.RefreshTokens, auth.UserPreferences, auth.Users, auth.Roles,
           auth.InboxState, auth.OutboxMessage, auth.OutboxState, auth.__EFMigrationsHistory;
DROP SCHEMA auth;
```

Then `docker compose up` re-migrates and re-seeds.

**Alpine and Indian currency.** The runtime images `apk add icu-libs` and set
`DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false`. Without ICU, `en-IN` silently falls back to invariant
culture and `₹25,60,000` renders as `₹2,560,000` — wrong, and wrong quietly.

**`API_BASE_URL` is read by the browser, not the container.** It is `http://localhost:5000`, not
`http://gateway:8080`. The latter resolves inside the Docker network and nowhere else.

**`SELECT * FROM identity.Users` fails.** There is no `identity` schema — it is `auth`. `IDENTITY`
is a reserved T-SQL keyword, so a schema by that name needs bracketing in every hand-written query
and produces `Incorrect syntax near the keyword 'identity'` when you forget.

**`sqlcmd` reports success on a broken query.** It exits `0` on a T-SQL syntax error unless you
pass `-b`. And DML against `auth.Users` fails with the baffling `Msg 1934` unless you pass `-I`
(`QUOTED_IDENTIFIER ON`), because the table carries filtered indexes.

---

## Database layout

One database, `Erp`, one schema per bounded context. Each service keeps its own `DbContext`, its
own migrations-history table, and its own outbox — all inside its own schema, so a domain write and
its integration event still commit in one local transaction.

```
Erp
 ├── auth.Users, auth.Roles, auth.RefreshTokens, auth.UserPreferences
 ├── auth.OutboxMessage, auth.OutboxState, auth.InboxState
 ├── auth.__EFMigrationsHistory
 └── hr.*, inventory.*, sales.*   (as those services land)
```

The connection-string **key** stays service-scoped — `ConnectionStrings:IdentityDb`, not
`:ErpDb` — even though every service currently points at the same database. Splitting Identity
back out into `SmartERP_Identity` later is then a change of value, not a change of code.

This reverses the original database-per-service decision. What it costs, and why it was accepted,
is recorded in [ADR-003](adr/ADR-003-single-database-schema-per-service.md). The short version:
**nothing now prevents a cross-schema join or foreign key**, and the first one written makes the
services undeployable apart.

---

## Migrations

Identity migrates on startup **in Development only**. In production N replicas would race to apply
the same migration and the loser would crash or half-apply it. Real deployments run the idempotent
script as a separate step before the new version rolls out:

```bash
dotnet ef migrations script --idempotent \
  --project    services/identity/SmartERP.Identity.Infrastructure \
  --startup-project services/identity/SmartERP.Identity.Api \
  --output     database/Erp_auth_schema.sql
```

Design-time commands need a connection string. From the host, Windows auth is simplest:

```powershell
$env:ConnectionStrings__IdentityDb = 'Server=DESKTOP-G1CLSFT\SQLEXPRESS;Database=Erp;Integrated Security=true;TrustServerCertificate=true'
$env:Jwt__SigningKey = 'design-time-only-key-at-least-32-bytes-long-000000'
$env:EventBus__Enabled = 'false'
```

---

## Reset

```bash
docker compose down -v     # drops RabbitMQ queues and logs. NOT the database.
docker compose up --build
```

Your data lives on your SQL Server now, so `-v` cannot destroy it. The seeder is idempotent, so
restarts are cheap. To wipe the application data, drop the `auth` schema — see *Things that will
bite you*.
