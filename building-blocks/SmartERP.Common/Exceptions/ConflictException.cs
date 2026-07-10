namespace SmartERP.Common.Exceptions;

/// <summary>
/// The request is well-formed but collides with the current state of the system:
/// a duplicate employee code, a warehouse that still holds stock being deleted,
/// an optimistic-concurrency clash on a stock row. Maps to <c>409 Conflict</c>.
/// </summary>
public sealed class ConflictException : SmartErpException
{
    public ConflictException(string message) : base(message)
    {
    }

    public ConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>
    /// The conventional duplicate-key message: <c>An Employee with Code 'EMP-0001' already exists.</c>
    /// </summary>
    public static ConflictException Duplicate(string entityName, string field, object value) =>
        new($"A {entityName} with {field} '{value}' already exists.");

    public override int StatusCode => 409;

    public override string ErrorCode => "CONFLICT";
}
