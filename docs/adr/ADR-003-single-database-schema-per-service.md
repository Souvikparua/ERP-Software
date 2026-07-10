# ADR-003 — One `Erp` database, schema per service, on the developer's own SQL Server

- **Status:** Accepted
- **Date:** 2026-07-10
- **Deciders:** Project owner (explicit), solution architect
- **Supersedes:** the *database-per-service* topology chosen when the microservices layout was agreed

## Context

The original topology decision was **DB per service on one SQL instance**, chosen explicitly over
schema-per-service. The reason recorded at the time:

> *schema-per-service … is not real service autonomy, and it tempts cross-schema joins that quietly
> recouple services. Cross-schema FK is **possible** → and that is exactly the problem.*

The project owner subsequently instructed:

> *this is my mssql server name: `DESKTOP-G1CLSFT\SQLEXPRESS`. here is one database i already
> created, name is `Erp`, you use this Db for my project*

That is schema-per-service. The two positions cannot both hold, so this ADR records which one won
and what it costs.

## Decision

**One database, `Erp`, on `DESKTOP-G1CLSFT\SQLEXPRESS`. One schema per bounded context.**

```
Erp
 ├── auth.*          Identity      (Users, Roles, RefreshTokens, UserPreferences)
 ├── auth.OutboxMessage / OutboxState / InboxState
 ├── auth.__EFMigrationsHistory
 ├── hr.*            (not built yet)
 ├── inventory.*     (not built yet)
 └── ...
```

Each service keeps:

- its **own `DbContext`** and its own `HasDefaultSchema(...)`
- its **own migrations history table**, inside its own schema
- its **own outbox and inbox tables**, inside its own schema, so a domain write and its integration
  event still commit in one local transaction
- a **service-scoped connection-string key** (`ConnectionStrings:IdentityDb`, not `:ErpDb`) even
  though every key currently holds the same value

The last point is the whole hedge: splitting Identity back into `SmartERP_Identity` later is a
change of *value*, not a change of *code*.

The `Erp` database was verified empty before anything was written to it — 0 tables, 0 views, 0
procedures. After migration it contains **0 objects outside the `auth` schema**.

## What this costs, stated plainly

The earlier objection was correct and is not neutralised by discipline:

- **Nothing prevents a cross-schema foreign key.** `hr.Employees.UserId → auth.Users.Id` is one
  `ALTER TABLE` away, and once it exists the two services can never be deployed apart.
- **Nothing prevents a cross-schema join.** The first `SELECT ... FROM sales.Invoices JOIN
  inventory.Products` will be faster than the integration-event read model and will look like a
  clever optimisation. It is the moment the architecture becomes a distributed monolith with extra
  network hops.
- **One backup, one restore, one point of failure.** A restore rewinds every service.
- **One connection pool.** A slow query in Reporting can starve Identity's logins.

The mitigations that remain:

- The topology is enforced *socially* now, not by the connection string. Code review is the control.
- Integration events still carry denormalised snapshots, so no service *needs* to reach across a
  schema. The temptation is what changed, not the design.

## Host changes required

A Linux container cannot present a Windows identity, and the instance shipped with TCP/IP off.
`build/host/enable-sql-for-docker.ps1` (elevated, idempotent, reversible):

| Change | From | To |
| --- | --- | --- |
| `SuperSocketNetLib\Tcp\Enabled` | `0` | `1` |
| `Tcp\IPAll\TcpDynamicPorts` | `0` | `''` |
| `Tcp\IPAll\TcpPort` | `''` | `1433` |
| `MSSQLServer\LoginMode` | `1` (Windows only) | `2` (Mixed) |
| login | — | `smarterp_app`, `db_owner` on `Erp` **only** |

`sa` is left disabled. The login is not `sysadmin` and cannot see the other 21 databases.

**No firewall rule is created.** Docker Desktop's `host-gateway` reaches the host over loopback —
a container connecting to `host.docker.internal:1433` appears to SQL Server as
`client_net_address = 127.0.0.1`, which Windows Firewall never filters. SQL Server listens on
`0.0.0.0:1433`, but with no inbound allow rule the default block policy keeps it off the LAN. The
script asserts that rather than assuming it.

Original values are captured to `build/host/sql-config-backup.json` **once** and never
re-captured, so a re-run cannot overwrite the record of how the machine used to be.
`build/host/rollback-sql-for-docker.ps1` restores them.

## Consequences

### Positive

- Uses the developer's existing instance and database, as instructed. No 1.5 GB SQL Server image,
  no second engine competing for RAM, no duplicate data.
- `docker compose down -v` no longer destroys the database. The seeder is idempotent, so restarts
  are cheap and the data persists.
- One connection string to configure.

### Negative

- Everything in *What this costs* above.
- The stack now depends on host configuration that is not in the repository. A fresh machine needs
  `enable-sql-for-docker.ps1` before `docker compose up` will work — captured in `docs/RUNNING.md`.
- Mixed Mode authentication is enabled on a machine where it previously was not. That is a
  permanent-until-rolled-back widening of the instance's authentication surface, mitigated by the
  login being scoped to one database and `sa` staying disabled.

## Reversal

Cheap, while no cross-schema reference exists:

1. Create `SmartERP_Identity` (and siblings).
2. Point `ConnectionStrings:IdentityDb` at it.
3. Run the migrations. Move rows.

It becomes expensive the moment someone writes the join. If that day arrives, this ADR is the
record of what was traded away and when.
