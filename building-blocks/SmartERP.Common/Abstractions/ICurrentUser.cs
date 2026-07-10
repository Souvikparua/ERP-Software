namespace SmartERP.Common.Abstractions;

/// <summary>
/// Who is making the current request, as seen by application and infrastructure code.
/// </summary>
/// <remarks>
/// <para>
/// Implemented in each API layer over <c>IHttpContextAccessor</c>. Application and Infrastructure
/// depend on this interface instead, which keeps ASP.NET Core out of both and - more usefully -
/// makes "what happens when an HR manager tries to approve their own leave" a unit test with a
/// stub, not an integration test with a fake JWT.
/// </para>
/// <para>
/// Everything here is nullable because background workers and MassTransit consumers run with no
/// user at all. Code that requires a user should call <see cref="RequireUserId"/> rather than
/// dereferencing <see cref="UserId"/> and hoping.
/// </para>
/// </remarks>
public interface ICurrentUser
{
    /// <summary>The authenticated user's id, or null for anonymous and background contexts.</summary>
    Guid? UserId { get; }

    string? UserName { get; }

    string? Email { get; }

    /// <summary>
    /// The HR employee record linked to this login, when one exists. The Attendance and Leave
    /// modules key off this rather than an id from the request body.
    /// </summary>
    Guid? EmployeeId { get; }

    /// <summary>Roles held. Empty, never null.</summary>
    IReadOnlyList<string> Roles { get; }

    bool IsAuthenticated { get; }

    /// <summary>
    /// Flows from the <c>X-Correlation-Id</c> header through every downstream call and message.
    /// </summary>
    string? CorrelationId { get; }

    bool IsInRole(string role);

    /// <summary>
    /// The user's id, or a thrown exception. Use where the operation is meaningless without a
    /// user - the audit interceptor's <c>CreatedBy</c>, an employee's own leave request.
    /// </summary>
    /// <exception cref="Exceptions.ForbiddenException">There is no authenticated user.</exception>
    Guid RequireUserId();
}
