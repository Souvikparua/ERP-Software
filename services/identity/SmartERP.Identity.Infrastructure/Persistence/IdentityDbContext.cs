using System.Reflection;
using Microsoft.EntityFrameworkCore;
using SmartERP.Common.Abstractions;
using SmartERP.EventBus.Outbox;
using SmartERP.Identity.Domain.Entities;

namespace SmartERP.Identity.Infrastructure.Persistence;

/// <summary>
/// The Identity context. Maps to the <c>auth</c> schema of the shared <c>Erp</c> database.
/// </summary>
/// <remarks>
/// Multi-tenant on a shared database: tenant-scoped rows are separated by <c>TenantId</c> and a global
/// query filter, never by remembering to add a <c>WHERE</c> at each call site.
/// </remarks>
public sealed class IdentityDbContext : DbContext
{
    private readonly ICurrentTenant _currentTenant;

    /// <param name="options">The context options, configured in Infrastructure DI.</param>
    /// <param name="currentTenant">
    /// Injected by DI. The global tenant filter reads it per query, so a request only ever sees its
    /// own tenant. Null-resolved contexts (login, seeding) see every tenant - by design.
    /// </param>
    public IdentityDbContext(DbContextOptions<IdentityDbContext> options, ICurrentTenant currentTenant)
        : base(options)
    {
        _currentTenant = currentTenant;
    }

    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<User> Users => Set<User>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<UserRole> UserRoles => Set<UserRole>();

    public DbSet<Permission> Permissions => Set<Permission>();

    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<UserPreference> UserPreferences => Set<UserPreference>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // "auth", not "identity". IDENTITY is a reserved T-SQL keyword, so `SELECT * FROM
        // identity.Users` fails without bracketing every time - a papercut for every human who
        // writes a report query, though EF itself always brackets and would never notice.
        modelBuilder.HasDefaultSchema("auth");

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(IdentityDbContext).Assembly);

        // MassTransit's OutboxMessage / OutboxState / InboxState, in THIS database. A domain write
        // and its integration event therefore commit in one transaction; there is no distributed
        // transaction and no window where one succeeds without the other.
        modelBuilder.AddOutboxAndInboxEntities();

        ApplyGlobalQueryFilters(modelBuilder);
    }

    /// <summary>
    /// Adds the soft-delete and tenant filters to every entity that needs them - <b>combined into a
    /// single filter per entity</b>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is the one subtlety that must not be got wrong. EF Core allows exactly <b>one</b>
    /// <c>HasQueryFilter</c> per entity; a second call silently <em>replaces</em> the first. Registering
    /// soft-delete and then tenant as two calls would leave every tenant-scoped entity with no
    /// soft-delete filter, and deleted rows would quietly reappear. So the predicates are built and
    /// AND-ed together, then registered once.
    /// </para>
    /// <para>
    /// The tenant clause is inert when no tenant is resolved (<c>!IsResolved</c>), which is what lets
    /// login read users across tenants and the seeder write into a chosen tenant. Because the filter
    /// references the injected <see cref="ICurrentTenant"/> - a captured context member - EF
    /// re-evaluates it per query rather than baking one tenant into the compiled model.
    /// </para>
    /// </remarks>
    private void ApplyGlobalQueryFilters(ModelBuilder modelBuilder)
    {
        var builder = typeof(IdentityDbContext)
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

    /// <summary>
    /// Builds the combined predicate for one entity type. Written with <c>EF.Property</c> so it works
    /// for any <typeparamref name="TEntity"/> without a compile-time constraint, and the three cases
    /// are spelled out rather than composed, so no expression-tree parameter-rebinding is needed.
    /// </summary>
    private System.Linq.Expressions.Expression<Func<TEntity, bool>> BuildGlobalFilter<TEntity>(
        bool softDeletable, bool tenantScoped)
        where TEntity : class
    {
        // `?? Guid.Empty`, not `.Value`: when no tenant is resolved TenantId is null, and EF extracts
        // BOTH sides of the OR as parameters before running SQL - `.Value` would throw during that
        // extraction even though the OR short-circuits at runtime.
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

        // tenant-scoped but not soft-deletable
        return e => !_currentTenant.IsResolved
                    || EF.Property<Guid>(e, nameof(ITenantScoped.TenantId)) == (_currentTenant.TenantId ?? Guid.Empty);
    }
}
