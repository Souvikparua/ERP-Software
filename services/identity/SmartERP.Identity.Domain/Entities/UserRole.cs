namespace SmartERP.Identity.Domain.Entities;

/// <summary>
/// Join entity between <see cref="User"/> and <see cref="Role"/>.
/// </summary>
/// <remarks>
/// <para>
/// Modelled explicitly rather than as an EF Core implicit many-to-many. The implicit version gives a
/// shadow join table you cannot query, cannot audit, and cannot extend. Here we can answer "when was
/// this user granted Admin, and by whom" - which is the first question asked after an incident, and
/// the one a shadow table cannot answer at all.
/// </para>
/// <para>
/// The composite key is (<see cref="UserId"/>, <see cref="RoleId"/>), so the database refuses a
/// duplicate grant rather than relying on <c>SetRoles</c> to be careful.
/// </para>
/// </remarks>
public sealed class UserRole
{
    /// <summary>EF Core materialisation constructor. Do not call.</summary>
    private UserRole() { }

    internal UserRole(Guid userId, Guid roleId)
    {
        UserId = userId;
        RoleId = roleId;
        AssignedAtUtc = DateTime.UtcNow;
    }

    public Guid UserId { get; private set; }

    public Guid RoleId { get; private set; }

    public DateTime AssignedAtUtc { get; private set; }

    public User User { get; private set; } = null!;

    public Role Role { get; private set; } = null!;
}
