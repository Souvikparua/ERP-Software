using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartERP.Common.Abstractions;
using SmartERP.Common.Models;
using SmartERP.Identity.Application.Dtos;
using SmartERP.Identity.Application.Services;

namespace SmartERP.Identity.Api.Controllers;

/// <summary>Sign in, refresh, sign out, change password.</summary>
[ApiController]
[Route("api/auth")]
[Produces("application/json")]
public sealed class AuthController : ControllerBase
{
    private readonly IAuthService _auth;
    private readonly ICurrentUser _currentUser;

    public AuthController(IAuthService auth, ICurrentUser currentUser)
    {
        _auth = auth;
        _currentUser = currentUser;
    }

    /// <summary>Exchanges credentials for an access token and a refresh token.</summary>
    /// <response code="200">Signed in.</response>
    /// <response code="400">The request was malformed.</response>
    /// <response code="422">Wrong credentials, or the account is locked or deactivated.</response>
    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<AuthResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ApiResponse<AuthResponse>>> Login(
        [FromBody] LoginRequest request, CancellationToken ct)
    {
        var result = await _auth.LoginAsync(request, ClientIp(), UserAgent(), ct);
        return Ok(ApiResponse<AuthResponse>.Ok(result, "Signed in successfully."));
    }

    /// <summary>
    /// Exchanges a refresh token for a new pair. The presented token is burned.
    /// </summary>
    /// <remarks>
    /// Presenting a token that was already rotated is treated as theft: the whole descendant chain,
    /// and every other session for that user, is revoked.
    /// </remarks>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<AuthResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ApiResponse<AuthResponse>>> Refresh(
        [FromBody] RefreshTokenRequest request, CancellationToken ct)
    {
        var result = await _auth.RefreshAsync(request, ClientIp(), UserAgent(), ct);
        return Ok(ApiResponse<AuthResponse>.Ok(result, "Token refreshed."));
    }

    /// <summary>
    /// Revokes the presented refresh token.
    /// </summary>
    /// <remarks>
    /// Anonymous on purpose. A client whose access token has already expired must still be able to
    /// sign out, and possession of the refresh token is itself the proof of who is asking. Always
    /// returns 200, whether or not the token existed - a distinct response would confirm validity.
    /// </remarks>
    [HttpPost("logout")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse>> Logout([FromBody] LogoutRequest request, CancellationToken ct)
    {
        await _auth.LogoutAsync(request, ct);
        return Ok(ApiResponse.Ok("Signed out."));
    }

    /// <summary>Revokes every active session for the caller.</summary>
    [HttpPost("logout-everywhere")]
    [Authorize]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ApiResponse>> LogoutEverywhere(CancellationToken ct)
    {
        await _auth.LogoutEverywhereAsync(_currentUser.RequireUserId(), ct);
        return Ok(ApiResponse.Ok("Signed out of all devices."));
    }

    /// <summary>
    /// Changes the caller's password, rotating the security stamp and killing every session.
    /// </summary>
    [HttpPost("change-password")]
    [Authorize]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ApiResponse>> ChangePassword(
        [FromBody] ChangePasswordRequest request, CancellationToken ct)
    {
        await _auth.ChangePasswordAsync(_currentUser.RequireUserId(), request, ct);
        return Ok(ApiResponse.Ok("Password changed. Please sign in again."));
    }

    /// <summary>The claims on the caller's token. Used by the SPA to rebuild its shell after a reload.</summary>
    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType(typeof(ApiResponse<AuthenticatedUser>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public ActionResult<ApiResponse<AuthenticatedUser>> Me()
    {
        var me = new AuthenticatedUser(
            _currentUser.RequireUserId(),
            _currentUser.UserName ?? string.Empty,
            _currentUser.Email ?? string.Empty,
            // FullName is not on ICurrentUser; read the claim directly.
            User.FindFirst(Common.Constants.ErpClaimTypes.FullName)?.Value ?? string.Empty,
            _currentUser.EmployeeId,
            _currentUser.Roles);

        return Ok(ApiResponse<AuthenticatedUser>.Ok(me));
    }

    /// <summary>
    /// The client's address, for the refresh-token audit trail.
    /// </summary>
    /// <remarks>
    /// Behind the gateway, <c>RemoteIpAddress</c> is the gateway. <c>X-Forwarded-For</c> carries the
    /// original, and is <b>attacker-controlled</b> - anyone can send any value. It is recorded for
    /// forensics and never used for an authorisation decision or a rate-limit key that matters.
    /// </remarks>
    private string? ClientIp()
    {
        var forwarded = Request.Headers["X-Forwarded-For"].FirstOrDefault();

        if (!string.IsNullOrWhiteSpace(forwarded))
        {
            // Left-most entry is the original client, as appended by the first proxy.
            var first = forwarded.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault();

            if (first is { Length: <= 45 })
            {
                return first;
            }
        }

        return HttpContext.Connection.RemoteIpAddress?.ToString();
    }

    private string? UserAgent()
    {
        var ua = Request.Headers.UserAgent.FirstOrDefault();
        return ua?.Length > 512 ? ua[..512] : ua;
    }
}
