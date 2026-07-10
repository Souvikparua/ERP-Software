using Microsoft.Extensions.Logging;
using SmartERP.Identity.Application.Abstractions;

namespace SmartERP.Identity.Infrastructure.Security;

/// <summary>
/// BCrypt password hashing.
/// </summary>
/// <remarks>
/// <para>
/// Work factor 12: roughly 250ms on a modern core. High enough that offline cracking of a leaked
/// hash table is expensive, low enough that a login does not feel broken. Raising it is a one-line
/// change and old hashes keep verifying, because the factor is encoded in the hash itself.
/// </para>
/// <para>
/// BCrypt truncates input at 72 bytes. <c>ChangePasswordRequestValidator</c> rejects anything longer
/// rather than letting two different passphrases silently hash to the same value.
/// </para>
/// </remarks>
public sealed class BCryptPasswordHasher : IPasswordHasher
{
    /// <summary>Cost parameter. Each increment doubles the work.</summary>
    private const int WorkFactor = 12;

    /// <summary>
    /// A real BCrypt hash of a throwaway value, used by <see cref="SimulateVerification"/>.
    /// </summary>
    /// <remarks>
    /// Computed once at type initialisation, not per call: generating it per call would cost a hash
    /// AND a verify, taking twice as long as the branch it is imitating - a timing signal in the
    /// opposite direction.
    /// </remarks>
    private static readonly string DummyHash = BCrypt.Net.BCrypt.HashPassword(
        "timing-equalisation-placeholder", WorkFactor);

    private readonly ILogger<BCryptPasswordHasher> _logger;

    public BCryptPasswordHasher(ILogger<BCryptPasswordHasher> logger) => _logger = logger;

    public string Hash(string password)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);
        return BCrypt.Net.BCrypt.HashPassword(password, WorkFactor);
    }

    public bool Verify(string password, string passwordHash)
    {
        if (string.IsNullOrEmpty(password) || string.IsNullOrEmpty(passwordHash))
        {
            return false;
        }

        try
        {
            return BCrypt.Net.BCrypt.Verify(password, passwordHash);
        }
        catch (BCrypt.Net.SaltParseException ex)
        {
            // A malformed hash in the database. Never throw to the caller: a 500 here tells an
            // attacker they found a user row with a corrupt hash, which is a user that exists.
            _logger.LogError(ex, "Stored password hash is malformed and could not be parsed");
            return false;
        }
    }

    public void SimulateVerification()
    {
        // The result is discarded on purpose. We are buying time, not an answer.
        _ = BCrypt.Net.BCrypt.Verify("timing-equalisation-placeholder", DummyHash);
    }
}
