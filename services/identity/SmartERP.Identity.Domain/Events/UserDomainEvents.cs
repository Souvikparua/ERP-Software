using SmartERP.Common.Abstractions;

namespace SmartERP.Identity.Domain.Events;

/// <summary>
/// Base for Identity's in-process domain events.
/// </summary>
/// <remarks>
/// <para>
/// These are <b>not</b> integration events. A domain event is private to this service, handled inside
/// the same transaction as the change that raised it, and dies at the transaction boundary. An
/// integration event (SmartERP.Contracts) is a public fact broadcast to other services.
/// </para>
/// <para>
/// They carry an id, not an entity. By the time a handler runs, the aggregate is tracked by the
/// DbContext and can be loaded from it; holding a reference invites a handler to mutate a half-saved
/// object, and makes the event impossible to serialise if we ever want to.
/// </para>
/// </remarks>
public abstract record UserDomainEvent : IDomainEvent
{
    protected UserDomainEvent(Guid userId)
    {
        UserId = userId;
        OccurredAtUtc = DateTime.UtcNow;
    }

    public Guid UserId { get; }

    public DateTime OccurredAtUtc { get; }
}

/// <summary>A user account was created. Handled by publishing <c>UserCreated</c> to the bus.</summary>
public sealed record UserCreatedDomainEvent(Guid UserId) : UserDomainEvent(UserId);

/// <summary>Email or display name changed. Other services hold denormalised copies.</summary>
public sealed record UserProfileUpdatedDomainEvent(Guid UserId) : UserDomainEvent(UserId);

/// <summary>Role assignments were replaced.</summary>
public sealed record UserRolesChangedDomainEvent(Guid UserId) : UserDomainEvent(UserId);

/// <summary>
/// The password was changed. Not published to the bus - no other service has any business
/// knowing when a password changed, and an event on a shared queue saying so is a gift to
/// anyone doing traffic analysis.
/// </summary>
public sealed record UserPasswordChangedDomainEvent(Guid UserId) : UserDomainEvent(UserId);

/// <summary>The account was deactivated and can no longer authenticate.</summary>
public sealed record UserDeactivatedDomainEvent(Guid UserId, string Reason) : UserDomainEvent(UserId);

/// <summary>The account was reactivated.</summary>
public sealed record UserReactivatedDomainEvent(Guid UserId) : UserDomainEvent(UserId);

/// <summary>
/// Too many consecutive failed sign-ins. Stays inside Identity: it feeds the audit log and,
/// in a later iteration, an alerting rule. Not a business fact other services care about.
/// </summary>
public sealed record UserLockedOutDomainEvent(Guid UserId, DateTime LockoutEndsAtUtc) : UserDomainEvent(UserId);
