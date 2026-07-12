using System.Security.Cryptography;
using System.Text;
using SmartERP.Common.Entities;

namespace SmartERP.Identity.Domain.Entities;

/// <summary>
/// One cell of the permission matrix: a <c>module:action</c> pair such as <c>employees:approve</c>.
/// </summary>
/// <remarks>
/// <para>
/// Global, not tenant-scoped. The catalogue of <em>possible</em> permissions is the same for every
/// tenant - what differs is which roles are granted which permissions, and that lives in
/// <see cref="RolePermission"/>. Seeded from <c>ErpPermissions.Catalogue</c>, never user-created:
/// a permission the code does not check for is a row that grants nothing.
/// </para>
/// <para>
/// The id is derived deterministically from the permission name, so <c>employees:approve</c> has the
/// same <see cref="BaseEntity.Id"/> in every environment. That means a <see cref="RolePermission"/>
/// grant is portable across a laptop, CI and production without re-resolving ids by string.
/// </para>
/// </remarks>
public sealed class Permission : AuditableEntity
{
    /// <summary>EF Core materialisation constructor. Do not call.</summary>
    private Permission() { }

    private Permission(Guid id, string module, string action) : base(id)
    {
        Module = module;
        Action = action;
        Name = $"{module}:{action}";
    }

    /// <summary>The row of the matrix, e.g. <c>employees</c>. Matches a constant on <c>ErpModules</c>.</summary>
    public string Module { get; private set; } = string.Empty;

    /// <summary>The column, e.g. <c>approve</c>. Matches a constant on <c>ErpActions</c>.</summary>
    public string Action { get; private set; } = string.Empty;

    /// <summary>The full <c>module:action</c> string. Unique. What <c>[RequirePermission]</c> asserts.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Creates a catalogue permission with a name-derived deterministic id.</summary>
    public static Permission Create(string module, string action)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(module);
        ArgumentException.ThrowIfNullOrWhiteSpace(action);

        return new Permission(DeterministicId($"{module}:{action}"), module, action);
    }

    /// <summary>
    /// A stable v3-style (MD5-namespaced) GUID from the permission name.
    /// </summary>
    /// <remarks>
    /// MD5 is used purely as a deterministic name-to-128-bits function here, not as a security
    /// primitive - there is nothing secret about the string "employees:approve". A cryptographic hash
    /// would be pointless overhead for a lookup key that is also public knowledge.
    /// </remarks>
    private static Guid DeterministicId(string name)
    {
        var hash = MD5.HashData(Encoding.UTF8.GetBytes($"smarterp:permission:{name}"));
        return new Guid(hash);
    }
}
