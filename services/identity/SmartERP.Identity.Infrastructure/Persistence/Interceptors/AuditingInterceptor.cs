using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SmartERP.Common.Abstractions;

namespace SmartERP.Identity.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Stamps <c>CreatedAtUtc</c>/<c>CreatedBy</c>, <c>ModifiedAtUtc</c>/<c>ModifiedBy</c>, and turns
/// deletes into soft deletes.
/// </summary>
/// <remarks>
/// An interceptor rather than a base-class override or a call in every service method, because the
/// one thing you can rely on is that somebody will forget. Audit columns filled in 90% of the time
/// are worse than none: they look trustworthy.
/// </remarks>
public sealed class AuditingInterceptor : SaveChangesInterceptor
{
    private readonly ICurrentUser _currentUser;
    private readonly IDateTimeProvider _clock;

    public AuditingInterceptor(ICurrentUser currentUser, IDateTimeProvider clock)
    {
        _currentUser = currentUser;
        _clock = clock;
    }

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

        var now = _clock.UtcNow;

        // Background workers, the seeder and MassTransit consumers have no user. "system" is honest;
        // leaving it null would make the column useless for filtering.
        var actor = _currentUser.UserName ?? _currentUser.UserId?.ToString() ?? "system";

        foreach (var entry in context.ChangeTracker.Entries<IAuditable>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.Entity.CreatedAtUtc = now;
                    entry.Entity.CreatedBy = actor;
                    break;

                case EntityState.Modified:
                    entry.Entity.ModifiedAtUtc = now;
                    entry.Entity.ModifiedBy = actor;

                    // Never let an update rewrite who created the row, even if the entity was
                    // constructed by hand and these properties happen to be set.
                    entry.Property(nameof(IAuditable.CreatedAtUtc)).IsModified = false;
                    entry.Property(nameof(IAuditable.CreatedBy)).IsModified = false;
                    break;
            }
        }

        foreach (var entry in context.ChangeTracker.Entries<ISoftDeletable>())
        {
            if (entry.State != EntityState.Deleted)
            {
                continue;
            }

            // Rewrite the DELETE into an UPDATE. An ERP has to answer "who deleted this invoice and
            // when" during an audit, and a physical delete cannot.
            entry.State = EntityState.Modified;
            entry.Entity.IsDeleted = true;
            entry.Entity.DeletedAtUtc = now;
            entry.Entity.DeletedBy = actor;
        }
    }
}
