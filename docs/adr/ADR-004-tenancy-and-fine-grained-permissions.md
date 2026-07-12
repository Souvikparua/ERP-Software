# ADR-004 — Shared-database multi-tenancy and a fine-grained permission matrix

- **Status:** Accepted
- **Date:** 2026-07-12
- **Deciders:** Project owner (explicit), solution architect
- **Extends:** [ADR-003](ADR-003-single-database-schema-per-service.md) (one `Erp` database, schema per service)

## Context

The owner asked for a large feature programme, two items of which are foundational because they touch
every table that will ever be created:

- **#5 Fine-grained permissions** — a `View/Create/Update/Delete/Approve/Reject/Export/Import/Print`
  matrix per module, replacing coarse `Admin/HR/Sales/...` role checks.
- **#9 Multi-tenant** + **#10 branches** — one deployment serving several companies.

Both are cheap to build into the foundation and expensive to retrofit onto populated tables, so they
are being done first, before the six domain services are written.

## Decision

### Multi-tenancy: shared database, `TenantId`, one global filter

Chosen over database-per-tenant, consistent with the single-`Erp`-database decision in ADR-003.

- A new `TenantEntity` base (in `SmartERP.Common`) carries `TenantId`. Aggregate roots a tenant owns
  derive from it; globals (`Tenant`, `Role`, `Permission`) do not.
- `TenantId` is stamped on insert by a `TenantInterceptor` from `ICurrentTenant`, and protected on
  update — never assigned in a service method, exactly like the audit columns.
- Reads are scoped by a **global query filter**. The tenant is resolved from a `tid` JWT claim, added
  to every token at login and read server-side. It is never trusted from a request body.
- The filter is **inert when no tenant is resolved**. Login runs before the caller is authenticated
  and must search users across tenants; the seeder and background jobs have no request. A resolved
  tenant scopes everything; a null tenant restricts nothing.

### The one thing that must not be got wrong

**EF Core allows exactly one query filter per entity.** Identity already had a soft-delete filter. A
second `HasQueryFilter` call for tenancy would have silently *replaced* it, and every tenant-scoped
table would have lost soft-delete — deleted rows reappearing in list screens. So the two predicates
are **combined into a single expression** (`!IsDeleted && (tenant unresolved || TenantId == current)`)
and registered once.

This is not a hypothetical. `build/probes/TenancyIsolation` asserts, against real SQL Server, that a
soft-deleted row stays hidden *to its own tenant* — the exact regression the combination prevents.

### Fine-grained permissions: a matrix, resolved server-side

- `ErpModules` × `ErpActions` define the matrix. A `Permission` is a `module:action` string with a
  **name-derived deterministic id**, so a grant is portable across environments.
- `ErpPermissions.Matrix` lists only the actions that make sense per module (a report is never
  "approved"), and `DefaultRoleGrants` is the seed — a starting point an admin then edits, not a cage.
- Grants live in `RolePermission` (role → permission). Roles and the catalogue are global; a tenant
  customising its own grants is a later enhancement.
- Permissions are **not** a JWT claim. A user with dozens of modules would bloat the token, so a
  service resolves a user's effective permissions from their roles server-side. `tid` is small and
  belongs on the token; the permission set is large and does not.

The seeder produced 83 permissions and 163 default grants (Admin 83, Inventory 32, HR 23, Sales 20,
Employee 5).

## Consequences

### Positive

- Every future entity gets tenant isolation for free by deriving from `TenantEntity`, and permission
  checks by referencing `ErpModules`/`ErpActions` — no per-module plumbing.
- Backward compatible. Existing users were backfilled to a default tenant (`hq`) by the migration;
  the coarse `[Authorize(Roles=...)]` still works alongside the new matrix during the transition.
- Proven, not asserted: 11/11 isolation checks, and the existing auth-flow / ui-smoke / outbox probes
  still pass unchanged.

### Negative / deferred

- **Username uniqueness is now per-tenant** (`UX_Users_Tenant_UserName`). True multi-tenant *login* —
  resolving which tenant a sign-in targets when the same username exists in two — is not built. With
  one seeded tenant it is a non-issue; it needs a subdomain/header or tenant-picker before a second
  tenant onboards. **Deferred, explicitly.**
- `[RequirePermission(module, action)]` endpoint enforcement, the permission-management UI, and audit
  of permission changes are the next increments. The data model and resolution exist; the HTTP
  surface does not yet.
- No FK from `User.TenantId` to `Tenants` — `TenantId` is a scoping discriminator, not a hard
  reference (a deliberate shared-DB-multitenancy trade). A FK + migration-seeded default tenant could
  add it later.
- `UserCreated` does not yet carry `TenantId`. Harmless today (no consumer); HR will need it, an
  append-only contract change, when it lands.

## Reversal

Cheap while single-tenant: drop the tenant filter and the `TenantId` column. The permission matrix is
additive and independent — it can stay or go on its own.
