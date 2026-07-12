using System.Security.Claims;
using SmartERP.Common.Abstractions;
using SmartERP.Common.Constants;

namespace SmartERP.Identity.Api.Services;

/// <summary>
/// Resolves the current tenant from the <c>tid</c> JWT claim.
/// </summary>
/// <remarks>
/// Lives in the API layer, over <see cref="IHttpContextAccessor"/>, so nothing below the HTTP boundary
/// references ASP.NET Core - the query filter and the tenant interceptor depend only on
/// <see cref="ICurrentTenant"/>. Returns null for an unauthenticated request (login) or a request with
/// no token (health checks), which the global query filter treats as "no tenant restriction".
/// </remarks>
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
