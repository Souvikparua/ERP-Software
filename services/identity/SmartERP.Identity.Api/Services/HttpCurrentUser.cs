using System.Security.Claims;
using SmartERP.Common.Abstractions;
using SmartERP.Common.Constants;
using SmartERP.Common.Exceptions;

namespace SmartERP.Identity.Api.Services;

/// <summary>
/// <see cref="ICurrentUser"/> over <see cref="IHttpContextAccessor"/>.
/// </summary>
/// <remarks>
/// Lives in the API layer, not Infrastructure, so nothing below the HTTP boundary references
/// ASP.NET Core. Every property returns null outside a request - the seeder and MassTransit
/// consumers run with no user, and that is normal rather than exceptional.
/// </remarks>
public sealed class HttpCurrentUser : ICurrentUser
{
    private readonly IHttpContextAccessor _accessor;

    public HttpCurrentUser(IHttpContextAccessor accessor) => _accessor = accessor;

    private ClaimsPrincipal? Principal => _accessor.HttpContext?.User;

    public Guid? UserId =>
        Guid.TryParse(Principal?.FindFirstValue(ErpClaimTypes.UserId), out var id) ? id : null;

    public string? UserName => Principal?.FindFirstValue(ErpClaimTypes.UserName);

    public string? Email => Principal?.FindFirstValue(ErpClaimTypes.Email);

    public Guid? EmployeeId =>
        Guid.TryParse(Principal?.FindFirstValue(ErpClaimTypes.EmployeeId), out var id) ? id : null;

    public IReadOnlyList<string> Roles =>
        Principal?.FindAll(ErpClaimTypes.Role).Select(c => c.Value).ToArray() ?? [];

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated ?? false;

    public string? CorrelationId =>
        _accessor.HttpContext?.Items[ErpHeaders.CorrelationId] as string;

    public bool IsInRole(string role) => Principal?.IsInRole(role) ?? false;

    public Guid RequireUserId() =>
        UserId ?? throw new ForbiddenException("This operation requires an authenticated user.");
}
