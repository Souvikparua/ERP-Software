namespace SmartERP.Contracts.Identity;

/// <summary>
/// A user account was created in the Identity service.
/// </summary>
/// <remarks>
/// HR consumes this to link a login to an <c>Employee</c> row; Reporting counts it.
/// Notice what is absent: no password hash, no security stamp, no refresh token. An integration
/// event is broadcast to a queue every service can bind to, so it must carry only what a
/// <em>consumer</em> legitimately needs. Credentials never leave Identity.
/// </remarks>
public sealed record UserCreated : IntegrationEvent
{
    public required Guid UserId { get; init; }

    /// <summary>
    /// The tenant the user belongs to. A consumer that creates or links a tenant-scoped row (HR
    /// linking an employee) must stamp it with this, or the new row lands in the wrong tenant - or,
    /// worse, tenant Guid.Empty, which no request can ever see.
    /// </summary>
    public required Guid TenantId { get; init; }

    public required string UserName { get; init; }

    public required string Email { get; init; }

    public required string FullName { get; init; }

    /// <summary>Roles at creation time. Later changes arrive as <see cref="UserRolesChanged"/>.</summary>
    public required IReadOnlyList<string> Roles { get; init; }

    /// <summary>
    /// The HR employee this login belongs to, when the account was created from an employee record.
    /// Null for the seeded administrator and for service accounts.
    /// </summary>
    public Guid? EmployeeId { get; init; }
}

/// <summary>
/// A user's display name or email changed. Services holding a denormalised copy update theirs.
/// </summary>
/// <remarks>
/// This is why <c>Invoice.CreatedByName</c> can exist in the Sales database without a foreign key
/// into Identity. The alternative - joining across service databases to render "created by" on a
/// list screen - is exactly what the topology forbids.
/// </remarks>
public sealed record UserProfileUpdated : IntegrationEvent
{
    public required Guid UserId { get; init; }

    public required string Email { get; init; }

    public required string FullName { get; init; }
}

/// <summary>
/// A user's role assignments changed. Sent as the complete new set, never as a delta.
/// </summary>
/// <remarks>
/// Deltas ("RoleAdded", "RoleRemoved") look tidier and are a trap: the bus delivers at-least-once
/// and does not guarantee ordering, so a consumer replaying <c>RoleRemoved(Admin)</c> after
/// <c>RoleAdded(Admin)</c> silently strips a privilege. Sending the full set makes the handler
/// idempotent and order-independent - the last message to land is correct regardless of what
/// preceded it.
/// </remarks>
public sealed record UserRolesChanged : IntegrationEvent
{
    public required Guid UserId { get; init; }

    /// <summary>The complete set of roles the user now holds.</summary>
    public required IReadOnlyList<string> Roles { get; init; }
}

/// <summary>
/// A user was deactivated, locked out, or soft-deleted. They can no longer authenticate.
/// </summary>
/// <remarks>
/// Consumers should stop attributing new work to this user, but must not delete historical rows.
/// The invoices a departed salesperson raised remain theirs; an ERP that rewrites history when
/// someone leaves the company is an ERP that fails its next audit.
/// </remarks>
public sealed record UserDeactivated : IntegrationEvent
{
    public required Guid UserId { get; init; }

    /// <summary>Free text for the audit trail: "Left company", "Locked after 5 failed attempts".</summary>
    public required string Reason { get; init; }
}

/// <summary>
/// A user was reactivated and may authenticate again.
/// </summary>
public sealed record UserReactivated : IntegrationEvent
{
    public required Guid UserId { get; init; }
}
