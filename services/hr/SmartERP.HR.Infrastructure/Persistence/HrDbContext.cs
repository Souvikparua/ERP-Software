using System.Reflection;
using Microsoft.EntityFrameworkCore;
using SmartERP.Common.Abstractions;
using SmartERP.EventBus.Outbox;
using SmartERP.HR.Domain.Entities;

namespace SmartERP.HR.Infrastructure.Persistence;

/// <summary>
/// The HR context. Maps to the <c>hr</c> schema of the shared <c>Erp</c> database.
/// </summary>
/// <remarks>
/// Same shape as Identity's context and for the same reasons: tenant isolation and soft delete are
/// enforced by a single combined global query filter (EF allows only one per entity), and the tenant
/// filter is inert when no tenant is resolved so that background work - the UserCreated consumer,
/// the seeder - can operate across tenants when it must.
/// </remarks>
public sealed class HrDbContext : DbContext
{
    private readonly ICurrentTenant _currentTenant;

    public HrDbContext(DbContextOptions<HrDbContext> options, ICurrentTenant currentTenant) : base(options)
    {
        _currentTenant = currentTenant;
    }

    public DbSet<Department> Departments => Set<Department>();

    public DbSet<Designation> Designations => Set<Designation>();

    public DbSet<Employee> Employees => Set<Employee>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.HasDefaultSchema("hr");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(HrDbContext).Assembly);

        // Outbox (for events HR will publish) and inbox (dedup for the events it consumes), in HR's
        // own schema and transaction.
        modelBuilder.AddOutboxAndInboxEntities();

        ApplyGlobalQueryFilters(modelBuilder);
    }

    private void ApplyGlobalQueryFilters(ModelBuilder modelBuilder)
    {
        var builder = typeof(HrDbContext)
            .GetMethod(nameof(BuildGlobalFilter), BindingFlags.Instance | BindingFlags.NonPublic)!;

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            var clr = entityType.ClrType;
            var softDeletable = typeof(ISoftDeletable).IsAssignableFrom(clr);
            var tenantScoped = typeof(ITenantScoped).IsAssignableFrom(clr);

            if (!softDeletable && !tenantScoped)
            {
                continue;
            }

            var lambda = (System.Linq.Expressions.LambdaExpression)builder
                .MakeGenericMethod(clr)
                .Invoke(this, [softDeletable, tenantScoped])!;

            modelBuilder.Entity(clr).HasQueryFilter(lambda);
        }
    }

    private System.Linq.Expressions.Expression<Func<TEntity, bool>> BuildGlobalFilter<TEntity>(
        bool softDeletable, bool tenantScoped)
        where TEntity : class
    {
        // `?? Guid.Empty`, not `.Value`: EF extracts both OR operands as parameters before running
        // SQL, and `.Value` on a null tenant would throw during that extraction.
        if (softDeletable && tenantScoped)
        {
            return e => !EF.Property<bool>(e, nameof(ISoftDeletable.IsDeleted))
                        && (!_currentTenant.IsResolved
                            || EF.Property<Guid>(e, nameof(ITenantScoped.TenantId)) == (_currentTenant.TenantId ?? Guid.Empty));
        }

        if (softDeletable)
        {
            return e => !EF.Property<bool>(e, nameof(ISoftDeletable.IsDeleted));
        }

        return e => !_currentTenant.IsResolved
                    || EF.Property<Guid>(e, nameof(ITenantScoped.TenantId)) == (_currentTenant.TenantId ?? Guid.Empty);
    }
}
