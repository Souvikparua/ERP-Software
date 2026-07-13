using Microsoft.AspNetCore.Mvc.Filters;
using SmartERP.Common.Authorization;
using SmartERP.Common.Constants;
using SmartERP.Common.Exceptions;

namespace SmartERP.HR.Api.Authorization;

/// <summary>
/// Requires the caller to hold a specific <c>module:action</c> permission, e.g.
/// <c>[RequirePermission(ErpModules.Employees, ErpActions.Create)]</c>.
/// </summary>
/// <remarks>
/// <para>
/// This is the fine-grained enforcement deferred in ADR-004, now delivered. It complements, rather
/// than replaces, <c>[Authorize]</c>: authentication (and the 401 for an anonymous caller) is handled
/// by the authorization middleware BEFORE this filter runs, so by here the user is known and this
/// only decides whether they may perform the action - a 403 if not.
/// </para>
/// <para>
/// Permissions are resolved from the caller's role claims through the code-defined matrix
/// (<see cref="PermissionResolver"/>), so there is no database call and no dependency on Identity.
/// See that class for the note on moving to editable, DB-backed grants later.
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
            // Thrown, not a short-circuit result, so the global exception middleware renders it in
            // the same ApiResponse shape as every other error, with a 403 and a trace id.
            throw new ForbiddenException($"You do not have permission to '{_permission}'.");
        }
    }
}
