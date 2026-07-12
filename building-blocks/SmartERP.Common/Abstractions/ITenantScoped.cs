namespace SmartERP.Common.Abstractions;

/// <summary>
/// Marks an entity that belongs to exactly one tenant.
/// </summary>
/// <remarks>
/// <para>
/// SmartERP is multi-tenant on a <b>shared database</b>: every tenant's rows live in the same tables,
/// separated by <see cref="TenantId"/>. Isolation is enforced by a global EF query filter, not by the
/// application remembering to add <c>WHERE TenantId = ...</c> - because the one time it forgets is a
/// cross-tenant data leak, which is the worst bug this system can have.
/// </para>
/// <para>
/// Not every table is tenant-scoped. A <c>Tenant</c> itself is global; a <c>RefreshToken</c> is looked
/// up by hash during a request that has no tenant context yet, so it is scoped through its owning user
/// rather than carrying its own filter. Apply this only to aggregate roots that a tenant owns.
/// </para>
/// </remarks>
public interface ITenantScoped
{
    /// <summary>
    /// The owning tenant. Stamped once by the tenant interceptor on insert and never changed -
    /// moving a row between tenants is a deliberate administrative act, not an ordinary update.
    /// </summary>
    Guid TenantId { get; }
}
