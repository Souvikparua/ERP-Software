using Microsoft.EntityFrameworkCore;
using SmartERP.Identity.Application.Abstractions;
using SmartERP.Identity.Domain.Entities;

namespace SmartERP.Identity.Infrastructure.Persistence.Repositories;

public sealed class UserRepository : IUserRepository
{
    private readonly IdentityDbContext _db;

    public UserRepository(IdentityDbContext db) => _db = db;

    public async Task<User?> FindByUserNameOrEmailAsync(string userNameOrEmail, CancellationToken ct = default)
    {
        var identifier = userNameOrEmail.Trim();
        var email = identifier.ToLowerInvariant();

        // Tracked: login mutates the user (failure counter, last-login, new refresh token).
        return await _db.Users
            .Include(u => u.UserRoles).ThenInclude(ur => ur.Role)
            .FirstOrDefaultAsync(u => u.UserName == identifier || u.Email == email, ct);
    }

    public async Task<User?> FindByIdAsync(Guid id, CancellationToken ct = default) =>
        await _db.Users
            .Include(u => u.UserRoles).ThenInclude(ur => ur.Role)
            .Include(u => u.RefreshTokens)
            .FirstOrDefaultAsync(u => u.Id == id, ct);

    public Task<bool> UserNameExistsAsync(string userName, CancellationToken ct = default) =>
        _db.Users.AnyAsync(u => u.UserName == userName.Trim(), ct);

    public Task<bool> EmailExistsAsync(string email, CancellationToken ct = default) =>
        _db.Users.AnyAsync(u => u.Email == email.Trim().ToLower(), ct);

    public void Add(User user) => _db.Users.Add(user);

    /// <summary>
    /// No-tracking projection source for list screens. Callers add their own Include().
    /// </summary>
    public IQueryable<User> Query() => _db.Users.AsNoTracking();
}

public sealed class RefreshTokenRepository : IRefreshTokenRepository
{
    /// <summary>
    /// Hard stop on chain walking. A legitimate rotation chain is as long as the number of refreshes
    /// in a refresh-token lifetime; a cycle - which a bug could create - would otherwise spin forever
    /// inside a request.
    /// </summary>
    private const int MaxChainDepth = 512;

    private readonly IdentityDbContext _db;

    public RefreshTokenRepository(IdentityDbContext db) => _db = db;

    public async Task<RefreshToken?> FindByHashAsync(string tokenHash, CancellationToken ct = default) =>
        await _db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == tokenHash, ct);

    public async Task<int> RevokeDescendantsAsync(
        string tokenHash, DateTime utcNow, string reason, CancellationToken ct = default)
    {
        var revoked = 0;
        var current = await _db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == tokenHash, ct);

        // Walk forward along ReplacedByTokenHash. The presented token is already revoked (it was
        // rotated); its children may not be, and the attacker holds one of them.
        var depth = 0;
        while (current?.ReplacedByTokenHash is { } nextHash && depth++ < MaxChainDepth)
        {
            var next = await _db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == nextHash, ct);
            if (next is null)
            {
                break;
            }

            if (!next.IsRevoked)
            {
                next.Revoke(utcNow, reason);
                revoked++;
            }

            current = next;
        }

        return revoked;
    }

    public void Add(RefreshToken token) => _db.RefreshTokens.Add(token);
}
