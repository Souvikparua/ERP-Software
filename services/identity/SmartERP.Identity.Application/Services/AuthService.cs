using System.Diagnostics;
using Microsoft.Extensions.Logging;
using SmartERP.Common.Abstractions;
using SmartERP.Common.Exceptions;
using SmartERP.Identity.Application.Abstractions;
using SmartERP.Identity.Application.Dtos;
using SmartERP.Identity.Domain.Entities;

namespace SmartERP.Identity.Application.Services;

/// <summary>Login, refresh, logout, change password.</summary>
public interface IAuthService
{
    Task<AuthResponse> LoginAsync(LoginRequest request, string? ipAddress, string? userAgent, CancellationToken ct = default);

    Task<AuthResponse> RefreshAsync(RefreshTokenRequest request, string? ipAddress, string? userAgent, CancellationToken ct = default);

    Task LogoutAsync(LogoutRequest request, CancellationToken ct = default);

    Task LogoutEverywhereAsync(Guid userId, CancellationToken ct = default);

    Task ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken ct = default);
}

/// <inheritdoc />
public sealed class AuthService : IAuthService
{
    /// <summary>
    /// The single message returned for every failed login, whatever actually went wrong.
    /// </summary>
    /// <remarks>
    /// "No such user", "wrong password" and "account disabled" are three different facts, and telling
    /// them apart is a gift to an attacker enumerating staff. One message, one status code, and -
    /// see <see cref="IPasswordHasher.SimulateVerification"/> - roughly one response time.
    /// </remarks>
    private const string InvalidCredentials = "Invalid username or password.";

    /// <summary>
    /// Every failed login takes at least this long, whatever the reason.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="IPasswordHasher.SimulateVerification"/> equalises the BCrypt cost, and that is not
    /// enough. The known-user branch additionally writes <c>FailedLoginAttempts</c> to the database;
    /// the unknown-user branch does not. Measured against the running stack, the two branches came
    /// back at <b>503 ms</b> and <b>267 ms</b> respectively - a 1.9x gap, and a perfectly usable
    /// oracle for enumerating every username in the company.
    /// </para>
    /// <para>
    /// So we pad instead of trying to balance. Both failure paths sleep until the request has taken
    /// a fixed floor, which is above the slowest branch. The remaining signal is scheduler jitter.
    /// </para>
    /// <para>
    /// The floor applies only to failures. A successful login is allowed to be fast, because by then
    /// the caller already has the password and there is nothing left to learn.
    /// </para>
    /// </remarks>
    private static readonly TimeSpan FailedLoginFloor = TimeSpan.FromMilliseconds(750);

    private readonly IUserRepository _users;
    private readonly IRefreshTokenRepository _refreshTokens;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPasswordHasher _passwordHasher;
    private readonly ITokenService _tokenService;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        IUserRepository users,
        IRefreshTokenRepository refreshTokens,
        IUnitOfWork unitOfWork,
        IPasswordHasher passwordHasher,
        ITokenService tokenService,
        IDateTimeProvider clock,
        ILogger<AuthService> logger)
    {
        _users = users;
        _refreshTokens = refreshTokens;
        _unitOfWork = unitOfWork;
        _passwordHasher = passwordHasher;
        _tokenService = tokenService;
        _clock = clock;
        _logger = logger;
    }

    public async Task<AuthResponse> LoginAsync(
        LoginRequest request, string? ipAddress, string? userAgent, CancellationToken ct = default)
    {
        // Started before any work, so the floor covers the database lookup too - a username that
        // exists takes longer to find than one that misses the unique index entirely.
        var startedAt = Stopwatch.GetTimestamp();

        var now = _clock.UtcNow;
        var user = await _users.FindByUserNameOrEmailAsync(request.UserNameOrEmail, ct);

        if (user is null)
        {
            // Burn comparable BCrypt CPU, then pad to the floor. Neither alone is sufficient.
            _passwordHasher.SimulateVerification();
            _logger.LogWarning("Login failed: no user matching {Identifier}", request.UserNameOrEmail);
            throw await UniformFailureAsync(startedAt, ct);
        }

        // Verify the password BEFORE reporting lockout or deactivation. Reversing this order tells
        // anyone with a username list which accounts are locked or disabled, without a password.
        var passwordCorrect = _passwordHasher.Verify(request.Password, user.PasswordHash);

        if (!passwordCorrect)
        {
            // Only count failures against real, signable accounts. Incrementing the counter for a
            // deactivated user achieves nothing and lets an attacker keep a leaver's account locked.
            if (user.IsActive)
            {
                user.RecordFailedLogin(now);
                await _unitOfWork.SaveChangesAsync(ct);
            }

            _logger.LogWarning(
                "Login failed: wrong password for {UserId}, attempt {Attempt}",
                user.Id, user.FailedLoginAttempts);

            throw await UniformFailureAsync(startedAt, ct);
        }

        // Password is right. Now it is safe to be specific: whoever holds the password already knows
        // the account exists, so a precise message costs nothing and saves a support call.
        if (user.IsLockedOut(now))
        {
            var minutes = Math.Max(1, (int)Math.Ceiling((user.LockoutEndsAtUtc!.Value - now).TotalMinutes));
            throw new BusinessRuleException(
                $"Account is locked after {User.MaxFailedLoginAttempts} failed attempts. Try again in {minutes} minute(s).",
                "ACCOUNT_LOCKED");
        }

        if (!user.IsActive)
        {
            throw new BusinessRuleException(
                "This account has been deactivated. Contact your administrator.", "ACCOUNT_DEACTIVATED");
        }

        user.RecordSuccessfulLogin(now);
        var response = await IssueTokensAsync(user, ipAddress, userAgent, ct);
        await _unitOfWork.SaveChangesAsync(ct);

        _logger.LogInformation("User {UserId} ({UserName}) signed in", user.Id, user.UserName);
        return response;
    }

    public async Task<AuthResponse> RefreshAsync(
        RefreshTokenRequest request, string? ipAddress, string? userAgent, CancellationToken ct = default)
    {
        var now = _clock.UtcNow;
        var presentedHash = _tokenService.HashRefreshToken(request.RefreshToken);
        var stored = await _refreshTokens.FindByHashAsync(presentedHash, ct);

        if (stored is null)
        {
            _logger.LogWarning("Refresh failed: token not recognised");
            throw new BusinessRuleException("Invalid refresh token.", "INVALID_REFRESH_TOKEN");
        }

        // ---- Replay detection ------------------------------------------------------------------
        // Refresh tokens are single-use. Seeing one that has already been rotated means either the
        // legitimate client retried after losing our response, or someone is replaying a stolen
        // token. We cannot tell which, and guessing wrong in the attacker's favour is unacceptable,
        // so we assume theft: kill the entire descendant chain. Both parties must log in again.
        if (stored.IsRotated)
        {
            var revoked = await _refreshTokens.RevokeDescendantsAsync(
                stored.TokenHash, now, "Replay of a rotated token detected", ct);

            var owner = await _users.FindByIdAsync(stored.UserId, ct);
            owner?.RevokeAllRefreshTokens(now, "Replay of a rotated token detected");

            await _unitOfWork.SaveChangesAsync(ct);

            _logger.LogError(
                "REFRESH TOKEN REPLAY for user {UserId}. Revoked {Count} descendant token(s) and all active sessions.",
                stored.UserId, revoked);

            throw new BusinessRuleException(
                "This session has been terminated for security reasons. Please sign in again.",
                "REFRESH_TOKEN_REPLAYED");
        }

        if (stored.IsRevoked)
        {
            throw new BusinessRuleException("Refresh token has been revoked.", "REFRESH_TOKEN_REVOKED");
        }

        if (stored.IsExpired(now))
        {
            throw new BusinessRuleException("Refresh token has expired. Please sign in again.", "REFRESH_TOKEN_EXPIRED");
        }

        var user = await _users.FindByIdAsync(stored.UserId, ct)
                   ?? throw new BusinessRuleException("Invalid refresh token.", "INVALID_REFRESH_TOKEN");

        // Re-checked on every refresh, not just at login. This is what bounds how long a sacked
        // employee keeps working access: at most one access-token lifetime.
        if (!user.CanSignIn(now))
        {
            throw new BusinessRuleException(
                "This account can no longer sign in.", "ACCOUNT_UNAVAILABLE");
        }

        // Rotate: burn the presented token, issue a fresh pair, and link them so replay detection
        // can walk the chain later.
        var response = await IssueTokensAsync(user, ipAddress, userAgent, ct, rotating: stored);
        await _unitOfWork.SaveChangesAsync(ct);

        _logger.LogInformation("Refreshed tokens for user {UserId}", user.Id);
        return response;
    }

    public async Task LogoutAsync(LogoutRequest request, CancellationToken ct = default)
    {
        var hash = _tokenService.HashRefreshToken(request.RefreshToken);
        var stored = await _refreshTokens.FindByHashAsync(hash, ct);

        // Idempotent and silent. Logging out with an unknown token is not an error worth telling the
        // caller about, and a distinct response would confirm whether a token is valid.
        if (stored is null || stored.IsRevoked)
        {
            return;
        }

        stored.Revoke(_clock.UtcNow, "User signed out");
        await _unitOfWork.SaveChangesAsync(ct);

        _logger.LogInformation("User {UserId} signed out", stored.UserId);
    }

    public async Task LogoutEverywhereAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _users.FindByIdAsync(userId, ct)
                   ?? throw new NotFoundException(nameof(User), userId);

        user.RevokeAllRefreshTokens(_clock.UtcNow, "Signed out of all devices");
        await _unitOfWork.SaveChangesAsync(ct);

        _logger.LogInformation("Revoked all sessions for user {UserId}", userId);
    }

    public async Task ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken ct = default)
    {
        var user = await _users.FindByIdAsync(userId, ct)
                   ?? throw new NotFoundException(nameof(User), userId);

        if (!_passwordHasher.Verify(request.CurrentPassword, user.PasswordHash))
        {
            // A wrong current password is a 400 on a field, not a generic login failure: the caller
            // is already authenticated, so there is nothing left to enumerate.
            throw new ValidationException(nameof(request.CurrentPassword), "Current password is incorrect.");
        }

        // ChangePassword rotates the security stamp and revokes every refresh token, so a stolen
        // session dies the moment the victim changes their password.
        user.ChangePassword(_passwordHasher.Hash(request.NewPassword), _clock.UtcNow);
        await _unitOfWork.SaveChangesAsync(ct);

        _logger.LogInformation("Password changed for user {UserId}; all sessions revoked", userId);
    }

    /// <summary>
    /// Pads the request out to <see cref="FailedLoginFloor"/>, then returns the exception to throw.
    /// </summary>
    /// <remarks>
    /// Returns the exception rather than throwing it so the compiler's definite-assignment analysis
    /// sees <c>throw await UniformFailureAsync(...)</c> as a terminating statement. An
    /// <c>async Task</c> that always throws cannot be annotated <c>[DoesNotReturn]</c> usefully, and
    /// the caller would be left with a nullable <c>user</c> it knows is non-null.
    /// </remarks>
    private async Task<BusinessRuleException> UniformFailureAsync(long startedAt, CancellationToken ct)
    {
        var elapsed = Stopwatch.GetElapsedTime(startedAt);
        var remaining = FailedLoginFloor - elapsed;

        if (remaining > TimeSpan.Zero)
        {
            // Task.Delay, not Thread.Sleep: this must not hold a thread-pool thread hostage while a
            // password spray is in flight. Under attack, the padding becomes free concurrency.
            await Task.Delay(remaining, ct);
        }

        return new BusinessRuleException(InvalidCredentials, "INVALID_CREDENTIALS");
    }

    /// <summary>
    /// Mints an access token and a refresh token, optionally burning the token being rotated.
    /// </summary>
    /// <remarks>Does not save. The caller owns the transaction boundary.</remarks>
    private async Task<AuthResponse> IssueTokensAsync(
        User user,
        string? ipAddress,
        string? userAgent,
        CancellationToken ct,
        RefreshToken? rotating = null)
    {
        var roles = user.UserRoles.Select(ur => ur.Role.Name).ToArray();

        var accessToken = _tokenService.CreateAccessToken(user, roles);
        var refresh = _tokenService.CreateRefreshToken();

        var newToken = RefreshToken.Issue(user.Id, refresh.Hash, refresh.ExpiresAtUtc, ipAddress, userAgent);

        // Link before adding, so the chain is intact even if SaveChanges fails and we retry.
        rotating?.Rotate(_clock.UtcNow, refresh.Hash);

        user.AddRefreshToken(newToken);
        _refreshTokens.Add(newToken);

        await Task.CompletedTask;

        return new AuthResponse(
            accessToken.Value,
            accessToken.ExpiresAtUtc,
            refresh.RawValue,
            refresh.ExpiresAtUtc,
            new AuthenticatedUser(user.Id, user.UserName, user.Email, user.FullName, user.EmployeeId, roles));
    }
}
