using Microsoft.AspNetCore.Mvc.Filters;
using SmartERP.Common.Authorization;
using SmartERP.Common.Constants;
using SmartERP.Common.Exceptions;

namespace SmartERP.Web.Authorization;

/// <summary>
/// Requires the caller to hold a specific <c>module:action</c> permission, e.g.
/// <c>[RequirePermission(ErpModules.Products, ErpActions.Create)]</c>.
/// </summary>
/// <remarks>
/// <para>
/// The fine-grained enforcement from ADR-004. It complements <c>[Authorize]</c>: authentication and
/// the 401 for an anonymous caller are handled by the authorization middleware BEFORE this filter
/// runs, so by here the user is known and this only decides whether they may act - a 403 if not.
/// </para>
/// <para>
/// Permissions are resolved from the caller's role claims through the code-defined matrix
/// (<see cref="PermissionResolver"/>): no database call, no dependency on Identity.
/// </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = false)]
public sealed class RequirePermissionAttribute : Attribute, IAuthorizationFilter
{
    private readonly string _permission;

    public RequirePermissionAttribute(string module, string action)
    {
        _permission = ErpPermissions.For(module, action);
    }

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var roles = context.HttpContext.User
            .FindAll(ErpClaimTypes.Role)
            .Select(claim => claim.Value);

        if (!PermissionResolver.HasPermission(roles, _permission))
        {
            throw new ForbiddenException($"You do not have permission to '{_permission}'.");
        }
    }
}
