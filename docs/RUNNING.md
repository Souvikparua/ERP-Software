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
| Free RAM | 4 GB | SQL Server alone reserves ~2 GB |

Nothing else. The .NET SDK and Node are needed only to develop outside containers.

---

## Start it

```bash
cp .env.example .env
```

Then **edit `.env`**. `docker-compose.yml` uses `${VAR:?message}` for every secret, so a missing
value stops the stack with a named error rather than starting a service with an empty signing key.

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

First run takes a few minutes: it pulls SQL Server (~1.5 GB), restores NuGet, and runs `npm ci`.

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

**SQL Server refuses to start.** Its password policy is ≥ 8 characters with three of {upper, lower,
digit, symbol}, and it reports a violation as a generic startup failure. Check
`docker compose logs sqlserver`.

**`depends_on` is not enough on its own.** SQL Server opens port 1433 seconds before it can accept a
login. Compose therefore waits on `condition: service_healthy`, and the healthcheck runs an actual
`sqlcmd -Q 'SELECT 1'` rather than a port probe. A TCP check would let Identity connect during
recovery and get a login error indistinguishable from a wrong password.

**The gateway 401s everything.** `JWT_SIGNING_KEY` must be byte-identical in the `identity` and
`gateway` services. Compose passes the same `${JWT_SIGNING_KEY}` to both; if you override one by
hand, tokens signed by Identity fail validation at the edge with no useful message.

**Alpine and Indian currency.** The runtime images `apk add icu-libs` and set
`DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false`. Without ICU, `en-IN` silently falls back to invariant
culture and `₹25,60,000` renders as `₹2,560,000` — wrong, and wrong quietly.

**`API_BASE_URL` is read by the browser, not the container.** It is `http://localhost:5000`, not
`http://gateway:8080`. The latter resolves inside the Docker network and nowhere else.

---

## Migrations

Identity migrates on startup **in Development only**. In production N replicas would race to apply
the same migration and the loser would crash or half-apply it. Real deployments run the idempotent
script as a separate step before the new version rolls out:

```bash
dotnet ef migrations script --idempotent \
  --project    services/identity/SmartERP.Identity.Infrastructure \
  --startup-project services/identity/SmartERP.Identity.Api \
  --output     database/SmartERP_Identity.sql
```

---

## Reset

```bash
docker compose down -v     # -v also drops the SQL and RabbitMQ volumes
docker compose up --build
```

Without `-v` the database survives, and the seeder is idempotent, so restarts are cheap.
