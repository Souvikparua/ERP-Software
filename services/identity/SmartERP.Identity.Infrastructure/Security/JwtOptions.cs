using System.Text;

namespace SmartERP.Identity.Infrastructure.Security;

/// <summary>
/// Bound from the <c>Jwt</c> configuration section. Shared by Identity (which signs) and by every
/// other service and the gateway (which validate).
/// </summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    /// <summary>
    /// Minimum signing key length. HMAC-SHA256 has a 256-bit block; a shorter key is simply padded,
    /// so a 16-character "secret" provides 128 bits at best and is brute-forceable offline against
    /// any token you have seen.
    /// </summary>
    public const int MinimumKeyBytes = 32;

    public string Issuer { get; set; } = "SmartERP.Identity";

    public string Audience { get; set; } = "SmartERP.Client";

    /// <summary>
    /// HMAC signing key. Never in appsettings.json - user-secrets locally, environment or a secrets
    /// store in Docker and CI.
    /// </summary>
    public string SigningKey { get; set; } = string.Empty;

    /// <summary>
    /// Access-token lifetime. Short, because an access token cannot be revoked: it is verified by
    /// signature alone, with no database round trip. Fifteen minutes bounds the damage from a stolen
    /// token, and the refresh flow (which does hit the database, and does check the security stamp)
    /// is what actually enforces revocation.
    /// </summary>
    public int AccessTokenMinutes { get; set; } = 15;

    /// <summary>
    /// Refresh-token lifetime. Seven days is a working week: a user who logs in on Monday is not
    /// asked again before Friday, and a laptop stolen over the weekend is useless by Tuesday.
    /// </summary>
    public int RefreshTokenDays { get; set; } = 7;

    /// <summary>
    /// Tolerance for clock skew between the signing service and the validating one.
    /// </summary>
    /// <remarks>
    /// The .NET default is <b>five minutes</b>, which silently extends every 15-minute access token
    /// to 20. Containers share the host clock; 30 seconds is generous.
    /// </remarks>
    public int ClockSkewSeconds { get; set; } = 30;

    /// <summary>Refuses to start on a configuration that would be insecure or silently broken.</summary>
    /// <exception cref="InvalidOperationException">The configuration is unusable.</exception>
    public void Validate(string environmentName)
    {
        if (string.IsNullOrWhiteSpace(SigningKey))
        {
            throw new InvalidOperationException(
                "Jwt:SigningKey is not configured. Set it via the environment variable Jwt__SigningKey, " +
                "or `dotnet user-secrets set Jwt:SigningKey <value>` for local development.");
        }

        var keyBytes = Encoding.UTF8.GetByteCount(SigningKey);
        if (keyBytes < MinimumKeyBytes)
        {
            throw new InvalidOperationException(
                $"Jwt:SigningKey is {keyBytes} bytes. HMAC-SHA256 needs at least {MinimumKeyBytes} bytes " +
                "of key material; a shorter key is zero-padded and can be brute-forced offline against " +
                "any token an attacker has observed.");
        }

        if (AccessTokenMinutes is < 1 or > 60)
        {
            throw new InvalidOperationException(
                "Jwt:AccessTokenMinutes must be between 1 and 60. An access token cannot be revoked, " +
                "so its lifetime is the window an attacker keeps a stolen one.");
        }

        if (RefreshTokenDays is < 1 or > 90)
        {
            throw new InvalidOperationException("Jwt:RefreshTokenDays must be between 1 and 90.");
        }

        var isProductionLike =
            environmentName.Equals("Production", StringComparison.OrdinalIgnoreCase) ||
            environmentName.Equals("Staging", StringComparison.OrdinalIgnoreCase);

        if (isProductionLike && SigningKey.Contains("development", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Jwt:SigningKey looks like a development placeholder. Refusing to start in '{environmentName}'.");
        }
    }
}
