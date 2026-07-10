using SmartERP.Common.Models;

namespace SmartERP.Identity.Application.Dtos;

/// <summary>A user row on the Users &amp; Roles admin screen.</summary>
public sealed record UserDto
{
    public Guid Id { get; init; }
    public string UserName { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string FullName { get; init; } = string.Empty;
    public Guid? EmployeeId { get; init; }
    public bool IsActive { get; init; }
    public DateTime? LastLoginAtUtc { get; init; }
    public DateTime CreatedAtUtc { get; init; }

    /// <summary>Role names, not ids. The grid renders names and the client never resolves a role id.</summary>
    public IReadOnlyList<string> Roles { get; init; } = [];

    /// <summary>True while a lockout is in force. Rendered as an "Locked" pill.</summary>
    public bool IsLockedOut { get; init; }
}

/// <summary>
/// Query string for <c>GET /api/users</c>. Extends the shared paging contract with Identity's filters.
/// </summary>
public sealed class UserQueryParameters : PagedRequest
{
    /// <summary>Filter to a single role name, e.g. <c>Sales</c>.</summary>
    public string? Role { get; set; }

    /// <summary>Null means "any". True/false filter on <c>IsActive</c>.</summary>
    public bool? IsActive { get; set; }
}
