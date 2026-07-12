using Riok.Mapperly.Abstractions;
using SmartERP.Identity.Application.Dtos;
using SmartERP.Identity.Domain.Entities;

namespace SmartERP.Identity.Application.Mapping;

/// <summary>
/// Maps <see cref="User"/> to <see cref="UserDto"/>. Source-generated at compile time.
/// </summary>
/// <remarks>
/// <para>
/// One direction only. There is no <c>ToEntity</c>, and there will not be one: <see cref="User"/> has
/// a private constructor and is created through <c>User.Create</c>, which enforces its invariants and
/// raises a domain event. A mapper that could construct one would be a hole straight through the
/// aggregate.
/// </para>
/// <para>
/// Every unmapped source member is listed explicitly. Mapperly emits <c>RMG020</c> for any source
/// property with no destination, so this list is not documentation - it is the compiler being told
/// that leaving <c>PasswordHash</c> and <c>SecurityStamp</c> off the DTO is deliberate. Add a
/// <c>PasswordHash</c> property to <see cref="UserDto"/> tomorrow and the build breaks on the
/// <see cref="MapperIgnoreSourceAttribute"/> rather than silently serialising a credential to the
/// admin screen.
/// </para>
/// </remarks>
[Mapper]
public static partial class UserMapper
{
    /// <summary>
    /// Projects the flat properties. <c>Roles</c> and <c>IsLockedOut</c> are derived, so they are
    /// filled in by <see cref="ToDto"/> rather than by convention.
    /// </summary>
    [MapperIgnoreSource(nameof(User.PasswordHash))]
    [MapperIgnoreSource(nameof(User.SecurityStamp))]
    // Not on the DTO: the admin screen only ever lists the caller's own tenant, so TenantId would be
    // the same value on every row. A cross-tenant super-admin view would add it back deliberately.
    [MapperIgnoreSource(nameof(User.TenantId))]
    [MapperIgnoreSource(nameof(User.UserRoles))]
    [MapperIgnoreSource(nameof(User.RefreshTokens))]
    [MapperIgnoreSource(nameof(User.DomainEvents))]
    [MapperIgnoreSource(nameof(User.FailedLoginAttempts))]
    [MapperIgnoreSource(nameof(User.LockoutEndsAtUtc))]
    [MapperIgnoreSource(nameof(User.CreatedBy))]
    [MapperIgnoreSource(nameof(User.ModifiedAtUtc))]
    [MapperIgnoreSource(nameof(User.ModifiedBy))]
    [MapperIgnoreSource(nameof(User.IsDeleted))]
    [MapperIgnoreSource(nameof(User.DeletedAtUtc))]
    [MapperIgnoreSource(nameof(User.DeletedBy))]
    [MapperIgnoreTarget(nameof(UserDto.Roles))]
    [MapperIgnoreTarget(nameof(UserDto.IsLockedOut))]
    private static partial UserDto MapCore(User user);

    /// <param name="user">The aggregate, with <c>UserRoles.Role</c> loaded.</param>
    /// <param name="utcNow">Injected so lockout state is evaluated against a testable clock.</param>
    public static UserDto ToDto(User user, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(user);

        var dto = MapCore(user);

        return dto with
        {
            Roles = user.UserRoles.Select(ur => ur.Role.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray(),
            IsLockedOut = user.IsLockedOut(utcNow)
        };
    }
}
