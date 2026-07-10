namespace SmartERP.Identity.Application.Abstractions;

/// <summary>
/// Hashes and verifies passwords. Implemented over BCrypt in Infrastructure.
/// </summary>
public interface IPasswordHasher
{
    /// <summary>Hashes a plaintext password. The salt and work factor live inside the result.</summary>
    string Hash(string password);

    /// <summary>Verifies a plaintext password against a stored hash.</summary>
    bool Verify(string password, string passwordHash);

    /// <summary>
    /// Burns roughly the same CPU time as a real <see cref="Verify"/>, and returns nothing.
    /// </summary>
    /// <remarks>
    /// Called on the "user does not exist" branch of login. Without it, a failed login for an unknown
    /// username returns in microseconds while a failed login for a known one takes ~100ms of BCrypt.
    /// That timing difference is a user-enumeration oracle: an attacker scripts it and learns every
    /// valid username in the company before trying a single password.
    /// </remarks>
    void SimulateVerification();
}
