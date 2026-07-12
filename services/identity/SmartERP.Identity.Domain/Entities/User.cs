using SmartERP.Common.Entities;
using SmartERP.Common.Guids;
using SmartERP.Identity.Domain.Events;

namespace SmartERP.Identity.Domain.Entities;

/// <summary>
/// A login. The aggregate root of the Identity context.
/// </summary>
/// <remarks>
/// <para>
/// State changes go through the methods on this type, not through property setters. That is not
/// ceremony: <see cref="RecordFailedLogin"/> is the only place that knows lockout policy, and
/// <see cref="ChangePassword"/> is the only place that remembers to bump the security stamp. A
/// public setter on <c>PasswordHash</c> is an invitation to forget the second half.
/// </para>
/// <para>
/// A user belongs to a tenant: the base is <see cref="TenantEntity"/>, so <c>TenantId</c> is stamped
/// on insert by the tenant interceptor. Login is the one flow that reads users across tenants - the
/// caller is not yet authenticated and has no tenant - which the global query filter allows by being
/// inert when no tenant is resolved.
/// </para>
/// </remarks>
public sealed class User : TenantEntity
{
    /// <summary>Consecutive failures before the account locks.</summary>
    public const int MaxFailedLoginAttempts = 5;

    /// <summary>How long a lockout lasts. Long enough to make brute force pointless, short
    /// enough that a fat-fingered warehouse clerk is not filing a ticket.</summary>
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    private readonly List<UserRole> _userRoles = [];
    private readonly List<RefreshToken> _refreshTokens = [];

    /// <summary>EF Core materialisation constructor. Do not call.</summary>
    private User() { }

    private User(Guid id, string userName, string email, string fullName, string passwordHash) : base(id)
    {
        UserName = userName;
        Email = email;
        FullName = fullName;
        PasswordHash = passwordHash;
        SecurityStamp = Guid.NewGuid().ToString("N");
        IsActive = true;
    }

    /// <summary>Login name. Unique, case-insensitively.</summary>
    public string UserName { get; private set; } = string.Empty;

    /// <summary>Unique, case-insensitively. Used for login and for password reset.</summary>
    public string Email { get; private set; } = string.Empty;

    public string FullName { get; private set; } = string.Empty;

    /// <summary>
    /// BCrypt hash, including its salt and work factor. Never leaves Infrastructure.
    /// </summary>
    /// <remarks>
    /// Not <c>[JsonIgnore]</c>-ed, because this type is never serialised. Domain entities do not
    /// cross the HTTP boundary; DTOs do. If you find yourself adding <c>[JsonIgnore]</c> here,
    /// something is returning a <see cref="User"/> from a controller.
    /// </remarks>
    public string PasswordHash { get; private set; } = string.Empty;

    /// <summary>
    /// Regenerated whenever the credentials or roles change. Embedded in every access token.
    /// </summary>
    /// <remarks>
    /// This is what makes "log me out everywhere" and "revoke the sacked employee's access" work
    /// against a stateless JWT. An access token carries the stamp it was minted with; the refresh
    /// endpoint compares it to the current one and refuses if they differ. Without it, an attacker
    /// holding a stolen token keeps their access for the token's full lifetime no matter how many
    /// times the victim changes their password.
    /// </remarks>
    public string SecurityStamp { get; private set; } = string.Empty;

    /// <summary>
    /// The HR employee record this login belongs to, if any. A plain <see cref="Guid"/>, not a
    /// navigation property: <c>Employee</c> lives in the HR service's database, and no foreign
    /// key crosses that boundary.
    /// </summary>
    public Guid? EmployeeId { get; private set; }

    /// <summary>False once deactivated. A deactivated user cannot authenticate.</summary>
    public bool IsActive { get; private set; }

    public DateTime? LastLoginAtUtc { get; private set; }

    /// <summary>Consecutive failed attempts. Reset to zero on any success.</summary>
    public int FailedLoginAttempts { get; private set; }

    /// <summary>When the lockout expires. Null when not locked out.</summary>
    public DateTime? LockoutEndsAtUtc { get; private set; }

    public IReadOnlyCollection<UserRole> UserRoles => _userRoles.AsReadOnly();

    public IReadOnlyCollection<RefreshToken> RefreshTokens => _refreshTokens.AsReadOnly();

    /// <summary>
    /// Creates a user. The caller supplies an already-hashed password - the domain does not know
    /// what BCrypt is, and should not.
    /// </summary>
    public static User Create(
        string userName,
        string email,
        string fullName,
        string passwordHash,
        Guid? employeeId = null) =>
        CreateWithId(SequentialGuid.NewGuid(), userName, email, fullName, passwordHash, employeeId);

    /// <summary>
    /// Creates a user with a caller-supplied, deterministic id. For the seeder only.
    /// </summary>
    /// <remarks>
    /// Seed rows must have identical ids in every environment, or a <c>UserRole</c> row exported from
    /// staging means nothing in production and a bug report quoting an id cannot be looked up. The
    /// alternative - reflecting over the protected <c>Id</c> setter - fails at runtime and hides the
    /// intent. See <see cref="Role.Seed"/> for the same reasoning.
    /// </remarks>
    public static User Seed(
        Guid id,
        string userName,
        string email,
        string fullName,
        string passwordHash,
        Guid? employeeId = null)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Seeded user id must be deterministic and non-empty.", nameof(id));
        }

        return CreateWithId(id, userName, email, fullName, passwordHash, employeeId);
    }

    private static User CreateWithId(
        Guid id,
        string userName,
        string email,
        string fullName,
        string passwordHash,
        Guid? employeeId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userName);
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        ArgumentException.ThrowIfNullOrWhiteSpace(fullName);
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);

        var user = new User(id, userName.Trim(), email.Trim().ToLowerInvariant(), fullName.Trim(), passwordHash)
        {
            EmployeeId = employeeId
        };

        user.RaiseDomainEvent(new UserCreatedDomainEvent(user.Id));
        return user;
    }

    /// <summary>
    /// True when the account is currently locked out.
    /// </summary>
    /// <param name="utcNow">Injected rather than read from the clock, so lockout expiry is testable.</param>
    public bool IsLockedOut(DateTime utcNow) =>
        LockoutEndsAtUtc.HasValue && LockoutEndsAtUtc.Value > utcNow;

    /// <summary>
    /// True when this user may authenticate at all, ignoring the password.
    /// </summary>
    public bool CanSignIn(DateTime utcNow) => IsActive && !IsDeleted && !IsLockedOut(utcNow);

    /// <summary>
    /// Records a failed password attempt, locking the account on the threshold.
    /// </summary>
    /// <remarks>
    /// Call this for a wrong password on an <em>existing, active</em> user. Do not call it when the
    /// username does not exist: an attacker who can observe which usernames start locking out has
    /// been handed a user enumeration oracle.
    /// </remarks>
    public void RecordFailedLogin(DateTime utcNow)
    {
        FailedLoginAttempts++;

        if (FailedLoginAttempts >= MaxFailedLoginAttempts)
        {
            LockoutEndsAtUtc = utcNow.Add(LockoutDuration);
            RaiseDomainEvent(new UserLockedOutDomainEvent(Id, LockoutEndsAtUtc.Value));
        }
    }

    /// <summary>
    /// Records a successful sign-in and clears any accumulated failure state.
    /// </summary>
    public void RecordSuccessfulLogin(DateTime utcNow)
    {
        FailedLoginAttempts = 0;
        LockoutEndsAtUtc = null;
        LastLoginAtUtc = utcNow;
    }

    /// <summary>
    /// Replaces the password hash and invalidates every token minted under the old one.
    /// </summary>
    /// <remarks>
    /// Rotating <see cref="SecurityStamp"/> is the whole point. Changing your password after a
    /// laptop is stolen must not leave the thief's access token working for another 15 minutes.
    /// Existing refresh tokens are revoked outright; access tokens die at the next refresh, when
    /// the stamp comparison fails.
    /// </remarks>
    public void ChangePassword(string newPasswordHash, DateTime utcNow)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(newPasswordHash);

        PasswordHash = newPasswordHash;
        RotateSecurityStamp();
        RevokeAllRefreshTokens(utcNow, "Password changed");

        RaiseDomainEvent(new UserPasswordChangedDomainEvent(Id));
    }

    public void UpdateProfile(string email, string fullName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        ArgumentException.ThrowIfNullOrWhiteSpace(fullName);

        var normalisedEmail = email.Trim().ToLowerInvariant();
        var changed = !string.Equals(Email, normalisedEmail, StringComparison.Ordinal)
                      || !string.Equals(FullName, fullName.Trim(), StringComparison.Ordinal);

        if (!changed)
        {
            return;
        }

        Email = normalisedEmail;
        FullName = fullName.Trim();

        RaiseDomainEvent(new UserProfileUpdatedDomainEvent(Id));
    }

    /// <summary>Links this login to an HR employee record.</summary>
    public void LinkToEmployee(Guid employeeId)
    {
        if (employeeId == Guid.Empty)
        {
            throw new ArgumentException("Employee id cannot be empty.", nameof(employeeId));
        }

        EmployeeId = employeeId;
    }

    public void Deactivate(DateTime utcNow, string reason)
    {
        if (!IsActive)
        {
            return;
        }

        IsActive = false;
        RotateSecurityStamp();
        RevokeAllRefreshTokens(utcNow, reason);

        RaiseDomainEvent(new UserDeactivatedDomainEvent(Id, reason));
    }

    public void Reactivate()
    {
        if (IsActive)
        {
            return;
        }

        IsActive = true;
        FailedLoginAttempts = 0;
        LockoutEndsAtUtc = null;

        RaiseDomainEvent(new UserReactivatedDomainEvent(Id));
    }

    /// <summary>
    /// Replaces the user's roles with <paramref name="roleIds"/>.
    /// </summary>
    /// <remarks>
    /// A wholesale replace, not add/remove. It rotates the security stamp, so a user demoted out of
    /// <c>Admin</c> loses admin the moment their access token is refreshed - rather than keeping it
    /// until the token expires on its own.
    /// </remarks>
    public void SetRoles(IEnumerable<Guid> roleIds, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(roleIds);

        var target = roleIds.Distinct().ToHashSet();
        var current = _userRoles.Select(ur => ur.RoleId).ToHashSet();

        if (target.SetEquals(current))
        {
            return;
        }

        _userRoles.RemoveAll(ur => !target.Contains(ur.RoleId));

        foreach (var roleId in target.Where(id => !current.Contains(id)))
        {
            _userRoles.Add(new UserRole(Id, roleId));
        }

        RotateSecurityStamp();
        RevokeAllRefreshTokens(utcNow, "Roles changed");

        RaiseDomainEvent(new UserRolesChangedDomainEvent(Id));
    }

    /// <summary>Issues a refresh token, replacing none. Rotation is handled by the token itself.</summary>
    public void AddRefreshToken(RefreshToken token)
    {
        ArgumentNullException.ThrowIfNull(token);
        _refreshTokens.Add(token);
    }

    /// <summary>
    /// Revokes every active refresh token. Used on logout-everywhere, password change,
    /// role change, deactivation, and on detecting a replayed token.
    /// </summary>
    public void RevokeAllRefreshTokens(DateTime utcNow, string reason)
    {
        foreach (var token in _refreshTokens.Where(t => t.IsActive(utcNow)))
        {
            token.Revoke(utcNow, reason);
        }
    }

    /// <summary>
    /// Invalidates every access token already issued for this user.
    /// </summary>
    private void RotateSecurityStamp() => SecurityStamp = Guid.NewGuid().ToString("N");
}
