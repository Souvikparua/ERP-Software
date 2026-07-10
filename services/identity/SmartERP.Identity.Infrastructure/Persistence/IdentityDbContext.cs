using Microsoft.EntityFrameworkCore;
using SmartERP.Common.Abstractions;
using SmartERP.EventBus.Outbox;
using SmartERP.Identity.Domain.Entities;

namespace SmartERP.Identity.Infrastructure.Persistence;

/// <summary>
/// The Identity service's own database, <c>SmartERP_Identity</c>.
/// </summary>
/// <remarks>
/// No other service opens a connection to it, and it holds no foreign key to any other service's
/// data. <see cref="User.EmployeeId"/> is a bare <see cref="Guid"/> pointing into the HR service,
/// enforced by nothing but the integration events that keep it honest.
/// </remarks>
public sealed class IdentityDbContext : DbContext
{
    public IdentityDbContext(DbContextOptions<IdentityDbContext> options) : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<UserRole> UserRoles => Set<UserRole>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<UserPreference> UserPreferences => Set<UserPreference>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // "auth", not "identity". IDENTITY is a reserved T-SQL keyword, so `SELECT * FROM
        // identity.Users` fails with "Incorrect syntax near the keyword 'identity'" and every
        // hand-written query needs [identity].[Users]. EF always brackets its identifiers and would
        // never notice; the humans writing the reporting queries and the DDL scripts would, daily.
        modelBuilder.HasDefaultSchema("auth");

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(IdentityDbContext).Assembly);

        // MassTransit's OutboxMessage / OutboxState / InboxState, in THIS database. A domain write
        // and its integration event therefore commit in one transaction; there is no distributed
        // transaction and no window where one succeeds without the other.
        modelBuilder.AddOutboxAndInboxEntities();

        ApplySoftDeleteFilters(modelBuilder);
    }

    /// <summary>
    /// Adds <c>WHERE IsDeleted = 0</c> to every query over a soft-deletable entity.
    /// </summary>
    /// <remarks>
    /// Applied by reflection rather than one <c>HasQueryFilter</c> call per entity. The manual version
    /// works right up until someone adds an entity and forgets, at which point deleted rows quietly
    /// reappear in a list screen. Use <c>IgnoreQueryFilters()</c> to see them on purpose.
    /// </remarks>
    private static void ApplySoftDeleteFilters(ModelBuilder modelBuilder)
    {
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (!typeof(ISoftDeletable).IsAssignableFrom(entityType.ClrType))
            {
                continue;
            }

            var parameter = System.Linq.Expressions.Expression.Parameter(entityType.ClrType, "e");
            var property = System.Linq.Expressions.Expression.Property(parameter, nameof(ISoftDeletable.IsDeleted));
            var notDeleted = System.Linq.Expressions.Expression.Not(property);
            var lambda = System.Linq.Expressions.Expression.Lambda(notDeleted, parameter);

            modelBuilder.Entity(entityType.ClrType).HasQueryFilter(lambda);
        }
    }
}
