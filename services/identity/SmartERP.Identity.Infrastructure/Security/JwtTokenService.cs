using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using SmartERP.Common.Abstractions;
using SmartERP.Common.Constants;
using SmartERP.Identity.Application.Abstractions;
using SmartERP.Identity.Domain.Entities;

namespace SmartERP.Identity.Infrastructure.Security;

/// <inheritdoc />
public sealed class JwtTokenService : ITokenService
{
    /// <summary>Refresh-token entropy. 256 bits: not guessable, not brute-forceable.</summary>
    private const int RefreshTokenBytes = 32;

    private readonly JwtOptions _options;
    private readonly IDateTimeProvider _clock;
    private readonly SigningCredentials _signingCredentials;

    public JwtTokenService(IOptions<JwtOptions> options, IDateTimeProvider clock)
    {
        _options = options.Value;
        _clock = clock;

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SigningKey));
        _signingCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
    }

    public AccessToken CreateAccessToken(User user, IReadOnlyCollection<string> roles)
    {
        var now = _clock.UtcNow;
        var expiresAt = now.AddMinutes(_options.AccessTokenMinutes);
        var tokenId = Guid.NewGuid().ToString("N");

        var claims = new List<Claim>
        {
            new(ErpClaimTypes.UserId, user.Id.ToString()),

            // The tenant the user belongs to. Every downstream service reads this to scope its
            // queries, so it must be on the token from the moment of login - a request whose token
            // carries no tenant would be treated as tenant-less and see nothing.
            new(ErpClaimTypes.TenantId, user.TenantId.ToString()),

            new(ErpClaimTypes.UserName, user.UserName),
            new(ErpClaimTypes.Email, user.Email),
            new(ErpClaimTypes.FullName, user.FullName),
            new(ErpClaimTypes.TokenId, tokenId),

            // The security stamp rides in the token. On refresh, Identity compares it to the current
            // one and refuses on mismatch - which is how a password change or a role demotion
            // invalidates tokens that were minted before it.
            new("stamp", user.SecurityStamp),

            new(JwtRegisteredClaimNames.Iat,
                new DateTimeOffset(now).ToUnixTimeSeconds().ToString(),
                ClaimValueTypes.Integer64)
        };

        if (user.EmployeeId.HasValue)
        {
            // Attendance and Leave key off this rather than an employeeId in the request body -
            // otherwise any authenticated user can clock in as anybody else.
            claims.Add(new Claim(ErpClaimTypes.EmployeeId, user.EmployeeId.Value.ToString()));
        }

        // One claim per role. [Authorize(Roles = "...")] and User.IsInRole() read these once the
        // validating service maps RoleClaimType to "role".
        claims.AddRange(roles.Select(role => new Claim(ErpClaimTypes.Role, role)));

        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            notBefore: now,
            expires: expiresAt,
            signingCredentials: _signingCredentials);

        var value = new JwtSecurityTokenHandler().WriteToken(token);
        return new AccessToken(value, expiresAt, tokenId);
    }

    public RefreshTokenPair CreateRefreshToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(RefreshTokenBytes);

        // Base64Url, not Base64: the token travels in JSON and, in some clients, a URL. '+' and '/'
        // survive neither reliably.
        var raw = Base64UrlEncoder.Encode(bytes);

        return new RefreshTokenPair(
            raw,
            HashRefreshToken(raw),
            _clock.UtcNow.AddDays(_options.RefreshTokenDays));
    }

    public string HashRefreshToken(string rawToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(rawToken);

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
        return Convert.ToHexString(hash);
    }
}
