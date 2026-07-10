namespace SmartERP.Common.Exceptions;

/// <summary>
/// The requested entity does not exist, or is soft-deleted, or belongs to a tenant the
/// caller cannot see. Maps to <c>404 Not Found</c>.
/// </summary>
/// <remarks>
/// Deliberately does not distinguish "never existed" from "you may not see it". Telling an
/// unauthorised caller that invoice <c>INV-2026-0042</c> exists but is not theirs leaks the
/// shape of the business - how many invoices, at what rate. Both cases return the same 404.
/// </remarks>
public sealed class NotFoundException : SmartErpException
{
    public NotFoundException(string message) : base(message)
    {
    }

    /// <summary>
    /// Builds the conventional message: <c>Employee with id '...' was not found.</c>
    /// </summary>
    /// <param name="entityName">Singular, human-readable: <c>Employee</c>, not <c>Employees</c>.</param>
    /// <param name="key">The identifier that missed.</param>
    public NotFoundException(string entityName, object key)
        : base($"{entityName} with id '{key}' was not found.")
    {
    }

    public override int StatusCode => 404;

    public override string ErrorCode => "NOT_FOUND";
}
