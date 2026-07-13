using System.Security.Claims;
using SmartERP.Common.Abstractions;
using SmartERP.Common.Constants;
using SmartERP.Common.Exceptions;

namespace SmartERP.HR.Api.Services;

/// <summary><see cref="ICurrentUser"/> over <see cref="IHttpContextAccessor"/>. Copied from Identity.</summary>
public sealed class HttpCurrentUser : ICurrentUser
{
    private readonly IHttpContextAccessor _accessor;

    public HttpCurrentUser(IHttpContextAccessor accessor) => _accessor = accessor;

    private ClaimsPrincipal? Principal => _accessor.HttpContext?.User;

    public Guid? UserId => Guid.TryParse(Principal?.FindFirstValue(ErpClaimTypes.UserId), out var id) ? id : null;
    public string? UserName => Principal?.FindFirstValue(ErpClaimTypes.UserName);
    public string? Email => Principal?.FindFirstValue(ErpClaimTypes.Email);
    public Guid? EmployeeId => Guid.TryParse(Principal?.FindFirstValue(ErpClaimTypes.EmployeeId), out var id) ? id : null;
    public IReadOnlyList<string> Roles => Principal?.FindAll(ErpClaimTypes.Role).Select(c => c.Value).ToArray() ?? [];
    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated ?? false;
    public string? CorrelationId => _accessor.HttpContext?.Items[ErpHeaders.CorrelationId] as string;
    public bool IsInRole(string role) => Principal?.IsInRole(role) ?? false;

    public Guid RequireUserId() =>
        UserId ?? throw new ForbiddenException("This operation requires an authenticated user.");
}

/// <summary>Resolves the tenant from the <c>tid</c> claim. Copied from Identity.</summary>
public sealed class HttpCurrentTenant : CurrentTenantBase
{
    private readonly IHttpContextAccessor _accessor;

    public HttpCurrentTenant(IHttpContextAccessor accessor) => _accessor = accessor;

    protected override Guid? ResolveFromContext()
    {
        var value = _accessor.HttpContext?.User.FindFirstValue(ErpClaimTypes.TenantId);
        return Guid.TryParse(value, out var tenantId) ? tenantId : null;
    }
}
