using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SmartERP.Common.Abstractions;
using SmartERP.Common.Entities;
using SmartERP.Contracts;
using SmartERP.Contracts.Identity;
using SmartERP.EventBus;
using SmartERP.Identity.Application.Abstractions;
using SmartERP.Identity.Domain.Entities;
using SmartERP.Identity.Domain.Events;

namespace SmartERP.Identity.Infrastructure.Persistence;

/// <summary>
/// Commits the transaction, translating domain events into integration events on the outbox first.
/// </summary>
/// <remarks>
/// <para><b>Why this lives outside the DbContext.</b> The obvious home for event dispatch is an
/// override of <c>SaveChangesAsync</c>. It cannot go there: with the MassTransit bus outbox,
/// <c>IPublishEndpoint</c> resolves the DbContext in order to stage its rows, so a DbContext that
/// depended on <see cref="IEventPublisher"/> would close a DI cycle. UnitOfWork sits above both.</para>
///
/// <para><b>Order is load-bearing.</b> Publish first, then <c>SaveChangesAsync</c>. Publishing adds
/// <c>OutboxMessage</c> rows to the same change tracker, so the single SaveChanges writes the domain
/// rows and the events in one transaction. Reverse the order and the outbox rows land in a second,
/// separate transaction - which is the exact failure the outbox exists to prevent.</para>
/// </remarks>
public sealed class UnitOfWork : IUnitOfWork
{
    private readonly IdentityDbContext _db;
    private readonly IEventPublisher _events;
    private readonly ILogger<UnitOfWork> _logger;

    public UnitOfWork(IdentityDbContext db, IEventPublisher events, ILogger<UnitOfWork> logger)
    {
        _db = db;
        _events = events;
        _logger = logger;
    }

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var integrationEvents = await DrainDomainEventsAsync(cancellationToken);

        if (integrationEvents.Count > 0)
        {
            // Stages outbox rows in _db. Nothing reaches RabbitMQ until the commit below succeeds.
            await _events.PublishManyAsync(integrationEvents, cancellationToken);
        }

        var written = await _db.SaveChangesAsync(cancellationToken);

        if (integrationEvents.Count > 0)
        {
            _logger.LogDebug("Committed {Rows} row(s) and {Events} integration event(s)",
                written, integrationEvents.Count);
        }

        return written;
    }

    /// <summary>
    /// Collects domain events off tracked aggregates and translates the ones that are other
    /// services' business into integration events.
    /// </summary>
    /// <remarks>
    /// Events are cleared as they are drained. A handler that raises further events during
    /// translation would not be picked up here - Identity has none, and if it grows one, this
    /// becomes a loop that drains until the change tracker is quiet.
    /// </remarks>
    private async Task<List<IntegrationEvent>> DrainDomainEventsAsync(CancellationToken cancellationToken)
    {
        var aggregates = _db.ChangeTracker
            .Entries<BaseEntity>()
            .Where(e => e.Entity.DomainEvents.Count > 0)
            .Select(e => e.Entity)
            .ToList();

        if (aggregates.Count == 0)
        {
            return [];
        }

        // Role names are needed by UserCreated and UserRolesChanged, and User.SetRoles builds
        // UserRole rows from ids alone - the Role navigation on a freshly assigned UserRole is null.
        // Resolving names off that navigation would publish an EMPTY role set, which every consumer
        // would faithfully apply, stripping the user's roles system-wide.
        //
        // There are five roles. Load them once into the change tracker and resolve by id.
        var roleNamesById = await LoadRoleNamesAsync(cancellationToken);

        var integrationEvents = new List<IntegrationEvent>();

        foreach (var aggregate in aggregates)
        {
            foreach (var domainEvent in aggregate.DomainEvents)
            {
                if (Translate(domainEvent, roleNamesById) is { } integrationEvent)
                {
                    integrationEvents.Add(integrationEvent);
                }
            }

            aggregate.ClearDomainEvents();
        }

        return integrationEvents;
    }

    /// <summary>
    /// Every role id to its name. Reads the change tracker first so a role added in this very
    /// transaction (the seeder's first run) is visible before it exists in the database.
    /// </summary>
    private async Task<Dictionary<Guid, string>> LoadRoleNamesAsync(CancellationToken cancellationToken)
    {
        var names = _db.ChangeTracker
            .Entries<Role>()
            .Select(e => e.Entity)
            .ToDictionary(r => r.Id, r => r.Name);

        var persisted = await _db.Roles
            .AsNoTracking()
            .Select(r => new { r.Id, r.Name })
            .ToListAsync(cancellationToken);

        foreach (var role in persisted)
        {
            names.TryAdd(role.Id, role.Name);
        }

        return names;
    }

    /// <summary>
    /// Maps an internal domain event onto the public contract, or returns null when the event is
    /// nobody else's business.
    /// </summary>
    /// <remarks>
    /// <see cref="UserPasswordChangedDomainEvent"/> and <see cref="UserLockedOutDomainEvent"/>
    /// deliberately return null. They land on Identity's audit log and go no further: an event on a
    /// broadcast queue announcing that a named user just changed their password is a gift to anyone
    /// doing traffic analysis, and no other service has a use for it.
    /// </remarks>
    private IntegrationEvent? Translate(
        IDomainEvent domainEvent, IReadOnlyDictionary<Guid, string> roleNamesById) => domainEvent switch
    {
        UserCreatedDomainEvent e when Find(e.UserId) is { } u => new UserCreated
        {
            UserId = u.Id,
            TenantId = u.TenantId,
            UserName = u.UserName,
            Email = u.Email,
            FullName = u.FullName,
            EmployeeId = u.EmployeeId,
            Roles = RoleNames(u, roleNamesById)
        },

        UserProfileUpdatedDomainEvent e when Find(e.UserId) is { } u => new UserProfileUpdated
        {
            UserId = u.Id,
            Email = u.Email,
            FullName = u.FullName
        },

        UserRolesChangedDomainEvent e when Find(e.UserId) is { } u => new UserRolesChanged
        {
            UserId = u.Id,
            Roles = RoleNames(u, roleNamesById)
        },

        UserDeactivatedDomainEvent e => new UserDeactivated
        {
            UserId = e.UserId,
            Reason = e.Reason
        },

        UserReactivatedDomainEvent e => new UserReactivated
        {
            UserId = e.UserId
        },

        // Internal only. Not published.
        UserPasswordChangedDomainEvent => null,
        UserLockedOutDomainEvent => null,

        _ => null
    };

    /// <summary>Finds the tracked aggregate the event refers to, without hitting the database.</summary>
    private User? Find(Guid userId) =>
        _db.ChangeTracker.Entries<User>().FirstOrDefault(e => e.Entity.Id == userId)?.Entity;

    /// <summary>
    /// Resolves the user's role names by id, never through the <c>UserRole.Role</c> navigation.
    /// </summary>
    /// <remarks>
    /// An id with no matching name means a <c>UserRole</c> pointing at a role that does not exist -
    /// a foreign key violation the database is about to reject anyway. Throwing here turns a silent
    /// "user published with fewer roles than they have" into a loud failure before anything commits.
    /// </remarks>
    private static string[] RoleNames(User user, IReadOnlyDictionary<Guid, string> roleNamesById) =>
        user.UserRoles
            .Select(ur => roleNamesById.TryGetValue(ur.RoleId, out var name)
                ? name
                : throw new InvalidOperationException(
                    $"User {user.Id} is assigned role {ur.RoleId}, which does not exist. " +
                    "Refusing to publish an integration event with an incomplete role set."))
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();
}
