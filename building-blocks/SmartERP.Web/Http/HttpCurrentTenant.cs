using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using SmartERP.Common.Abstractions;
using SmartERP.Common.Constants;

namespace SmartERP.Web.Http;

/// <summary>
/// Resolves the current tenant from the <c>tid</c> JWT claim.
/// </summary>
/// <remarks>
/// Over <see cref="IHttpContextAccessor"/>, so the query filter and tenant interceptor depend only on
/// <see cref="ICurrentTenant"/>. Returns null for an unauthenticated request (login) or one with no
/// token (health checks), which the global query filter treats as "no tenant restriction".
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
