namespace SmartERP.Common.Exceptions;

/// <summary>
/// The caller is authenticated, and is not allowed to do this. Maps to <c>403 Forbidden</c>.
/// </summary>
/// <remarks>
/// <para>
/// 403, not 401. A 401 means "I do not know who you are, present a token"; the Angular interceptor
/// answers it by attempting a silent refresh and, failing that, bouncing to the login page. A 403
/// means "I know exactly who you are and the answer is still no" - refreshing the token changes
/// nothing, so the interceptor must not retry.
/// </para>
/// <para>
/// Most authorisation is declarative - <c>[Authorize(Policy = ErpPolicies.CanApproveLeave)]</c>
/// on the action. This exception is for rules a policy attribute cannot express because they
/// depend on the row: an HR manager may approve leave, but not their own.
/// </para>
/// </remarks>
public sealed class ForbiddenException : SmartErpException
{
    public ForbiddenException()
        : base("You do not have permission to perform this action.")
    {
    }

    public ForbiddenException(string message) : base(message)
    {
    }

    public override int StatusCode => 403;

    public override string ErrorCode => "FORBIDDEN";
}
