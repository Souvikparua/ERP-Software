using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SmartERP.Common.Abstractions;

namespace SmartERP.Identity.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Stamps <see cref="ITenantScoped.TenantId"/> on insert, and protects it on update.
/// </summary>
/// <remarks>
/// <para>
/// The write-side companion to the global query filter. The filter stops a request <em>reading</em>
/// another tenant's rows; this interceptor stops it <em>writing</em> a row without a tenant, or into
/// the wrong one. Together they mean no service method ever mentions <c>TenantId</c> - which is the
/// point, because the method that has to remember is the method that eventually forgets.
/// </para>
/// <para>
/// Runs before <see cref="AuditingInterceptor"/> or after - order does not matter, they touch
/// different columns. Both are registered on the context.
/// </para>
/// </remarks>
public sealed class TenantInterceptor : SaveChangesInterceptor
{
    private const string TenantIdProperty = nameof(ITenantScoped.TenantId);

    private readonly ICurrentTenant _currentTenant;

    public TenantInterceptor(ICurrentTenant currentTenant) => _currentTenant = currentTenant;

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Apply(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData, InterceptionResult<int> result)
    {
        Apply(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    private void Apply(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        foreach (var entry in context.ChangeTracker.Entries<ITenantScoped>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    // Only stamp an unset tenant, so an explicit administrative assignment (moving a
                    // row into a specific tenant) is respected and re-stamping is idempotent.
                    if (entry.Entity.TenantId == Guid.Empty)
                    {
                        // RequireTenantId throws when no tenant is resolved. Creating a tenant-scoped
                        // row with no tenant is a bug - a 500, not a silent write into Guid.Empty that
                        // the filter would then hide from everyone. The seeder resolves a tenant via
                        // ICurrentTenant.Change(...) precisely to satisfy this.
                        entry.Property(TenantIdProperty).CurrentValue = _currentTenant.RequireTenantId();
                    }
                    break;

                case EntityState.Modified:
                    // A tenant is assigned once and never changes on an ordinary update. Reverting the
                    // modified flag means even a hand-constructed entity cannot drift between tenants.
                    entry.Property(TenantIdProperty).IsModified = false;
                    break;
            }
        }
    }
}
