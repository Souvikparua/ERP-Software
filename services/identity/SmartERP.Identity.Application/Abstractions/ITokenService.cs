using SmartERP.Identity.Domain.Entities;

namespace SmartERP.Identity.Application.Abstractions;

/// <summary>A freshly minted access token and when it dies.</summary>
public sealed record AccessToken(string Value, DateTime ExpiresAtUtc, string TokenId);

/// <summary>
/// A refresh token in both forms: the raw value handed to the client, and the SHA-256 we persist.
/// </summary>
/// <remarks>
/// Returned as a pair precisely once, at issue time. The raw value is never recoverable afterwards -
/// that is the point of storing only the hash.
/// </remarks>
public sealed record RefreshTokenPair(string RawValue, string Hash, DateTime ExpiresAtUtc);

/// <summary>
/// Issues JWTs and refresh tokens.
/// </summary>
public interface ITokenService
{
    /// <summary>
    /// Mints a signed access token carrying the user's id, name, email, roles, employee id
    /// and current security stamp.
    /// </summary>
    AccessToken CreateAccessToken(User user, IReadOnlyCollection<string> roles);

    /// <summary>Generates 256 bits of cryptographic randomness and its hash.</summary>
    RefreshTokenPair CreateRefreshToken();

    /// <summary>
    /// Hashes a refresh token presented by a client, so it can be looked up by hash.
    /// </summary>
    /// <remarks>
    /// Must be a plain, deterministic SHA-256 - not a salted hash. We need to <em>find</em> the row by
    /// this value, and a salted hash is different every time. That is safe here only because the input
    /// is 256 bits of randomness, not a guessable password: there is no dictionary to precompute.
    /// </remarks>
    string HashRefreshToken(string rawToken);
}
