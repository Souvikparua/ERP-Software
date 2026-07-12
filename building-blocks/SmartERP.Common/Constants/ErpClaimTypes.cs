namespace SmartERP.Common.Constants;

/// <summary>
/// Custom JWT claim types SmartERP issues alongside the standard registered claims.
/// </summary>
/// <remarks>
/// Short names on purpose. Every claim rides in the <c>Authorization</c> header on every request to
/// every service; a URI-shaped claim type like
/// <c>http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier</c> costs ~70 bytes each
/// time. Keep the token small enough to stay well under proxy header limits.
/// </remarks>
public static class ErpClaimTypes
{
    /// <summary>The user's <c>Guid</c> id. Standard <c>sub</c>.</summary>
    public const string UserId = "sub";

    /// <summary>
    /// The tenant the user belongs to. Every authenticated request carries it, and it is enforced
    /// server-side by the global query filter - never trusted from a request body.
    /// </summary>
    /// <remarks>
    /// Short <c>tid</c>, not <c>tenant_id</c>: this claim rides on every request to every service, so
    /// the bytes matter. Permissions are deliberately NOT a claim - a user with a dozen modules would
    /// blow the token size, so permissions are resolved server-side from the user's roles instead.
    /// </remarks>
    public const string TenantId = "tid";

    /// <summary>Login name. Standard-ish <c>preferred_username</c>, shortened.</summary>
    public const string UserName = "uname";

    public const string Email = "email";

    /// <summary>Display name for the navbar avatar menu.</summary>
    public const string FullName = "name";

    /// <summary>
    /// Role. Repeated once per role held. Mapped to <see cref="System.Security.Claims.ClaimsIdentity.RoleClaimType"/>
    /// during token validation so that <c>[Authorize(Roles = ...)]</c> and <c>User.IsInRole()</c> work.
    /// </summary>
    public const string Role = "role";

    /// <summary>
    /// The HR employee record this login corresponds to, when there is one.
    /// Absent for service accounts and for the seeded administrator.
    /// </summary>
    /// <remarks>
    /// This is what lets the Attendance module answer "check in <em>whom</em>" without trusting an
    /// employeeId sent in the request body - which would let any authenticated user clock in as
    /// anyone else.
    /// </remarks>
    public const string EmployeeId = "emp_id";

    /// <summary>
    /// Randomly generated per token. Recorded on the refresh-token row so that a single
    /// refresh token can be traced to the exact access tokens it minted, and so that
    /// replay of a rotated token is detectable.
    /// </summary>
    public const string TokenId = "jti";
}

/// <summary>
/// Header names SmartERP sets or reads at the edge.
/// </summary>
public static class ErpHeaders
{
    /// <summary>
    /// Assigned by the gateway if the client did not supply one, then propagated into every
    /// downstream HTTP call and onto every RabbitMQ message. One user action, one id, across
    /// eight processes. Without it, correlating a failed invoice with the stock-reservation
    /// exception that caused it is archaeology.
    /// </summary>
    public const string CorrelationId = "X-Correlation-Id";

    /// <summary>Echoed back on every response so the client can quote it in a bug report.</summary>
    public const string TraceId = "X-Trace-Id";
}
