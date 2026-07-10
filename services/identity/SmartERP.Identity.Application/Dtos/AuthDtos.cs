namespace SmartERP.Identity.Application.Dtos;

/// <summary>Credentials presented to <c>POST /api/auth/login</c>.</summary>
/// <param name="UserNameOrEmail">Either identifier works; users forget which they signed up with.</param>
/// <param name="Password">Plaintext, over TLS. Never logged.</param>
public sealed record LoginRequest(string UserNameOrEmail, string Password);

/// <summary>Presented to <c>POST /api/auth/refresh</c>.</summary>
public sealed record RefreshTokenRequest(string RefreshToken);

/// <summary>Presented to <c>POST /api/auth/logout</c>.</summary>
public sealed record LogoutRequest(string RefreshToken);

/// <summary>Presented to <c>POST /api/auth/change-password</c>.</summary>
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

/// <summary>
/// What a successful login or refresh returns.
/// </summary>
/// <remarks>
/// <see cref="AccessToken"/> is short-lived and goes in the <c>Authorization</c> header.
/// <see cref="RefreshToken"/> is long-lived, single-use, and is the only thing worth stealing -
/// which is why it is rotated on every use and stored server-side only as a hash.
/// </remarks>
public sealed record AuthResponse(
    string AccessToken,
    DateTime AccessTokenExpiresAtUtc,
    string RefreshToken,
    DateTime RefreshTokenExpiresAtUtc,
    AuthenticatedUser User);

/// <summary>The bits of the user the client needs to render the shell: avatar, name, role-based nav.</summary>
public sealed record AuthenticatedUser(
    Guid Id,
    string UserName,
    string Email,
    string FullName,
    Guid? EmployeeId,
    IReadOnlyList<string> Roles);
