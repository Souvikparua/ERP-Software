using SmartERP.Common.Constants;

namespace SmartERP.Common.Authorization;

/// <summary>
/// Resolves a user's effective permissions from the roles on their token.
/// </summary>
/// <remarks>
/// <para>
/// Pure logic, no database and no HTTP - so every service can enforce <c>[RequirePermission]</c>
/// without calling Identity and without the permission set bloating the JWT. The token carries the
/// user's ROLES (small, bounded); this maps roles to permissions through the code-defined matrix in
/// <see cref="ErpPermissions.DefaultRoleGrants"/>.
/// </para>
/// <para>
/// <b>Known limitation, deliberately taken now.</b> This reads the <em>seeded</em> role -> permission
/// grants from code. Until the permission-management screen lets an administrator edit grants in the
/// database, the code map IS the source of truth and this is exact. When editable grants arrive,
/// enforcement moves to a cached read of <c>auth.RolePermissions</c> (kept fresh by an integration
/// event) and this class becomes its in-memory fallback. The call sites - <c>HasPermission</c> - do
/// not change.
/// </para>
/// </remarks>
public static class PermissionResolver
{
    /// <summary>The union of every permission the given roles grant.</summary>
    public static IReadOnlySet<string> Resolve(IEnumerable<string> roles)
    {
        var permissions = new HashSet<string>(StringComparer.Ordinal);

        foreach (var role in roles)
        {
            if (ErpPermissions.DefaultRoleGrants.TryGetValue(role, out var granted))
            {
                permissions.UnionWith(granted);
            }
        }

        return permissions;
    }

    /// <summary>True when any of the user's roles grants <paramref name="permission"/> (a <c>module:action</c>).</summary>
    public static bool HasPermission(IEnumerable<string> roles, string permission)
    {
        foreach (var role in roles)
        {
            if (ErpPermissions.DefaultRoleGrants.TryGetValue(role, out var granted)
                && Array.IndexOf(granted, permission) >= 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Convenience overload composing the <c>module:action</c> string.</summary>
    public static bool HasPermission(IEnumerable<string> roles, string module, string action) =>
        HasPermission(roles, ErpPermissions.For(module, action));
}
