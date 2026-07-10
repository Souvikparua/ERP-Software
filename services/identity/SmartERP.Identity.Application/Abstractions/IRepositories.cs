using SmartERP.Identity.Domain.Entities;

namespace SmartERP.Identity.Application.Abstractions;

/// <summary>Reads and writes <see cref="User"/> aggregates.</summary>
public interface IUserRepository
{
    /// <summary>
    /// Finds an active-or-not user by login name or email, with roles loaded.
    /// </summary>
    /// <remarks>
    /// Returns soft-deleted users too? No - the global query filter excludes them. A deleted user
    /// simply does not exist as far as login is concerned, which is what we want.
    /// </remarks>
    Task<User?> FindByUserNameOrEmailAsync(string userNameOrEmail, CancellationToken cancellationToken = default);

    Task<User?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<bool> UserNameExistsAsync(string userName, CancellationToken cancellationToken = default);

    Task<bool> EmailExistsAsync(string email, CancellationToken cancellationToken = default);

    void Add(User user);

    /// <summary>
    /// Composition escape hatch for list screens: filter, search, sort and page in one round trip.
    /// </summary>
    /// <remarks>
    /// No-tracking. A list endpoint never mutates what it reads, and change tracking on 100 users
    /// with their roles is wasted allocation on the hot path.
    /// </remarks>
    IQueryable<User> Query();
}

/// <summary>Reads and writes <see cref="RefreshToken"/> rows.</summary>
public interface IRefreshTokenRepository
{
    /// <summary>
    /// Finds a token by its SHA-256, with the owning user and their roles loaded.
    /// </summary>
    Task<RefreshToken?> FindByHashAsync(string tokenHash, CancellationToken cancellationToken = default);

    /// <summary>
    /// Walks the <c>ReplacedByTokenHash</c> chain from <paramref name="tokenHash"/> forward and
    /// revokes every descendant.
    /// </summary>
    /// <remarks>
    /// Called on replay detection. Revoking only the presented token is useless - the attacker (or the
    /// victim) already holds the token that replaced it, and can keep going. The whole lineage has to die.
    /// </remarks>
    Task<int> RevokeDescendantsAsync(
        string tokenHash, DateTime utcNow, string reason, CancellationToken cancellationToken = default);

    void Add(RefreshToken token);
}

/// <summary>
/// Commits the unit of work, dispatching domain events onto the outbox first.
/// </summary>
/// <remarks>
/// The one place a transaction is committed. It publishes integration events into the same
/// transaction as the rows that caused them, which is the entire reason the outbox exists.
/// </remarks>
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
