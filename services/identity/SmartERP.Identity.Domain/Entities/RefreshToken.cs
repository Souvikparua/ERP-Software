using SmartERP.Common.Entities;

namespace SmartERP.Identity.Domain.Entities;

/// <summary>
/// A single-use, rotating refresh token.
/// </summary>
/// <remarks>
/// <para><b>Rotation.</b> Every refresh burns the presented token and issues a new one, linked back
/// via <see cref="ReplacedByTokenHash"/>. A refresh token is therefore valid exactly once.</para>
///
/// <para><b>Replay detection.</b> Because tokens are single-use, a <em>second</em> presentation of an
/// already-rotated token means one of two things: the legitimate client retried after its response was
/// lost, or an attacker is replaying a stolen token. The two are indistinguishable from the server's
/// seat, so the safe response is to assume theft and revoke the entire descendant chain - which forces
/// both the attacker and the real user to log in again. Annoying once; catastrophic never.</para>
///
/// <para>Without rotation, a stolen refresh token is a permanent credential: it works until it expires,
/// the theft is invisible, and the victim's password change does not help because the thief simply keeps
/// refreshing.</para>
///
/// <para><b>Only the hash is stored.</b> <see cref="TokenHash"/> holds SHA-256 of the token, never the
/// token itself. A leaked database backup then yields no usable credentials. The raw token exists only
/// in the response body and in the client's memory.</para>
///
/// <para>SHA-256 rather than BCrypt here, deliberately. The token is 256 bits of cryptographic
/// randomness, so it has no entropy problem for a slow hash to compensate for, and refresh runs on
/// every page load - a work-factor-12 BCrypt on that path is a self-inflicted denial of service.
/// Passwords are the opposite case, and get BCrypt.</para>
/// </remarks>
public sealed class RefreshToken : BaseEntity
{
    /// <summary>EF Core materialisation constructor. Do not call.</summary>
    private RefreshToken() { }

    private RefreshToken(Guid userId, string tokenHash, DateTime expiresAtUtc, string? createdByIp, string? userAgent)
    {
        UserId = userId;
        TokenHash = tokenHash;
        ExpiresAtUtc = expiresAtUtc;
        CreatedAtUtc = DateTime.UtcNow;
        CreatedByIp = createdByIp;
        UserAgent = userAgent;
    }

    public Guid UserId { get; private set; }

    /// <summary>SHA-256 of the raw token, hex-encoded. Indexed, unique.</summary>
    public string TokenHash { get; private set; } = string.Empty;

    public DateTime ExpiresAtUtc { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    /// <summary>Set when the token is rotated or explicitly revoked. Null while active.</summary>
    public DateTime? RevokedAtUtc { get; private set; }

    /// <summary>Why it was revoked. Read during an incident, so make it say something.</summary>
    public string? RevokedReason { get; private set; }

    /// <summary>
    /// Hash of the token that superseded this one. Forms a linked list, walked by
    /// replay detection to revoke a compromised chain.
    /// </summary>
    public string? ReplacedByTokenHash { get; private set; }

    /// <summary>Recorded for the audit trail. Never trusted for authorisation.</summary>
    public string? CreatedByIp { get; private set; }

    public string? UserAgent { get; private set; }

    /// <summary>Rotated tokens are revoked but not expired; this distinguishes them.</summary>
    public bool IsRotated => ReplacedByTokenHash is not null;

    public bool IsRevoked => RevokedAtUtc.HasValue;

    public bool IsExpired(DateTime utcNow) => ExpiresAtUtc <= utcNow;

    /// <summary>Usable: neither revoked nor expired.</summary>
    public bool IsActive(DateTime utcNow) => !IsRevoked && !IsExpired(utcNow);

    public static RefreshToken Issue(
        Guid userId,
        string tokenHash,
        DateTime expiresAtUtc,
        string? createdByIp = null,
        string? userAgent = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);

        if (userId == Guid.Empty)
        {
            throw new ArgumentException("User id cannot be empty.", nameof(userId));
        }

        return new RefreshToken(userId, tokenHash, expiresAtUtc, createdByIp, userAgent);
    }

    /// <summary>
    /// Burns this token and records which token replaced it.
    /// </summary>
    public void Rotate(DateTime utcNow, string replacementTokenHash)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(replacementTokenHash);

        if (IsRevoked)
        {
            throw new InvalidOperationException(
                "Refresh token has already been revoked. Rotating it again would lose the reason it was revoked.");
        }

        RevokedAtUtc = utcNow;
        RevokedReason = "Rotated";
        ReplacedByTokenHash = replacementTokenHash;
    }

    public void Revoke(DateTime utcNow, string reason)
    {
        if (IsRevoked)
        {
            return;
        }

        RevokedAtUtc = utcNow;
        RevokedReason = string.IsNullOrWhiteSpace(reason) ? "Revoked" : reason;
    }
}
