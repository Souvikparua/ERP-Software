namespace SmartERP.Common.Abstractions;

/// <summary>
/// Which tenant the current operation belongs to.
/// </summary>
/// <remarks>
/// <para>
/// Resolved in the API layer from the <c>tid</c> JWT claim (see <c>HttpCurrentTenant</c>), so
/// Application and Infrastructure depend on this interface and never on ASP.NET Core.
/// </para>
/// <para>
/// <b>Null is a valid, meaningful state.</b> Login runs before the caller is authenticated, so it has
/// no tenant and must be able to search users across every tenant to find the one signing in. The
/// seeder and background workers have no request at all. The global query filter is therefore written
/// to be <em>inert</em> when the tenant is unresolved: no tenant, no restriction. Every authenticated
/// business endpoint has a resolved tenant, so ordinary reads and writes are always scoped.
/// </para>
/// </remarks>
public interface ICurrentTenant
{
    /// <summary>The tenant id, or null when unresolved (anonymous, login, seeding, background work).</summary>
    Guid? TenantId { get; }

    bool IsResolved { get; }

    /// <summary>
    /// The tenant id, or a thrown exception. Use where a tenant is mandatory - stamping
    /// <see cref="ITenantScoped.TenantId"/> on a new row that has no tenant is a bug, not a 4xx.
    /// </summary>
    /// <exception cref="InvalidOperationException">No tenant is resolved.</exception>
    Guid RequireTenantId();

    /// <summary>
    /// Overrides the resolved tenant for the duration of the returned scope.
    /// </summary>
    /// <remarks>
    /// The seeder and any cross-tenant maintenance job run without a request, so they set the tenant
    /// explicitly: <c>using (currentTenant.Change(tenantId)) { ... }</c>. Nesting restores the previous
    /// value on dispose, so scopes compose.
    /// </remarks>
    IDisposable Change(Guid tenantId);
}

/// <summary>
/// Shared <see cref="ICurrentTenant"/> plumbing: the ambient override, leaving subclasses to supply
/// only how a tenant is read from their context.
/// </summary>
/// <remarks>
/// The override is an <see cref="AsyncLocal{T}"/> so it flows across awaits within one logical call
/// and does not bleed between concurrent requests. Registered scoped, but the override is per async
/// flow rather than per instance, which is what a nested <c>Change</c> inside an async method needs.
/// </remarks>
public abstract class CurrentTenantBase : ICurrentTenant
{
    private readonly AsyncLocal<Guid?> _overrideTenantId = new();

    /// <summary>The override wins; otherwise fall back to whatever the concrete context resolves.</summary>
    public Guid? TenantId => _overrideTenantId.Value ?? ResolveFromContext();

    public bool IsResolved => TenantId.HasValue;

    public Guid RequireTenantId() =>
        TenantId ?? throw new InvalidOperationException(
            "No tenant is resolved for the current operation. An authenticated request must carry a " +
            "'tid' claim; a background or seed operation must wrap its work in ICurrentTenant.Change(...).");

    public IDisposable Change(Guid tenantId)
    {
        var previous = _overrideTenantId.Value;
        _overrideTenantId.Value = tenantId;
        return new Restore(this, previous);
    }

    /// <summary>Reads the tenant from the concrete context (a JWT claim, a message header, ...).</summary>
    protected abstract Guid? ResolveFromContext();

    private sealed class Restore(CurrentTenantBase owner, Guid? previous) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            owner._overrideTenantId.Value = previous;
        }
    }
}
