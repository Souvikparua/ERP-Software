using SmartERP.Common.Entities;

namespace SmartERP.Identity.Domain.Entities;

/// <summary>
/// One of the five SmartERP roles. Seeded, not user-created.
/// </summary>
/// <remarks>
/// <para>
/// Roles are a closed set (<c>ErpRoles.All</c>) because <c>ErpPolicies.PolicyRoles</c> maps
/// capabilities onto role names at compile time. A role created at runtime would satisfy no policy
/// and grant nothing - a confusing no-op. There is deliberately no <c>Role.Create</c> for arbitrary
/// names; the seeder calls <see cref="Seed"/>.
/// </para>
/// <para>
/// If the business genuinely needs custom roles, the fix is permission-based authorisation
/// (a <c>Permission</c> entity, roles composed of permissions, policies asserting permissions),
/// not loosening this type.
/// </para>
/// </remarks>
public sealed class Role : AuditableEntity
{
    private readonly List<UserRole> _userRoles = [];

    /// <summary>EF Core materialisation constructor. Do not call.</summary>
    private Role() { }

    private Role(Guid id, string name, string description) : base(id)
    {
        Name = name;
        NormalisedName = name.ToUpperInvariant();
        Description = description;
    }

    /// <summary>Matches a constant on <c>ErpRoles</c> exactly, case included.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Uppercased, for a case-insensitive unique index without a collation dependency.</summary>
    public string NormalisedName { get; private set; } = string.Empty;

    public string Description { get; private set; } = string.Empty;

    public IReadOnlyCollection<UserRole> UserRoles => _userRoles.AsReadOnly();

    /// <summary>
    /// Creates a seeded role with a deterministic id.
    /// </summary>
    /// <remarks>
    /// The id is passed in rather than generated. Seed data must be idempotent across environments:
    /// a developer's local database, CI, and production all need <c>Admin</c> to have the same
    /// <see cref="Guid"/>, or a <c>UserRole</c> row exported from one is meaningless in another.
    /// </remarks>
    public static Role Seed(Guid id, string name, string description)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (id == Guid.Empty)
        {
            throw new ArgumentException("Seeded role id must be deterministic and non-empty.", nameof(id));
        }

        return new Role(id, name, description);
    }
}
