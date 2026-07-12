namespace SmartERP.Identity.Domain.Entities;

/// <summary>
/// A grant: this role holds this permission. The join between <see cref="Role"/> and
/// <see cref="Permission"/>.
/// </summary>
/// <remarks>
/// <para>
/// Keyed by <c>(RoleId, PermissionId)</c>, so the database - not application code - guarantees a role
/// cannot be granted the same permission twice.
/// </para>
/// <para>
/// Created through <see cref="Role.Grant"/> rather than constructed directly, so the aggregate root
/// stays in charge of its own grants. The parameterless constructor exists only for EF.
/// </para>
/// </remarks>
public sealed class RolePermission
{
    /// <summary>EF Core materialisation constructor. Do not call.</summary>
    private RolePermission() { }

    internal RolePermission(Guid roleId, Guid permissionId, DateTime grantedAtUtc)
    {
        RoleId = roleId;
        PermissionId = permissionId;
        GrantedAtUtc = grantedAtUtc;
    }

    public Guid RoleId { get; private set; }

    public Guid PermissionId { get; private set; }

    /// <summary>When the grant was made. Part of the audit story for "who could do what, when".</summary>
    public DateTime GrantedAtUtc { get; private set; }

    /// <summary>Navigation to the granted permission. Loaded when resolving a user's effective rights.</summary>
    public Permission Permission { get; private set; } = null!;
}
