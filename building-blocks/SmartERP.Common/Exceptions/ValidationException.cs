namespace SmartERP.Common.Exceptions;

/// <summary>
/// One or more fields failed validation. Maps to <c>400 Bad Request</c> with a per-field
/// error dictionary the Angular Reactive Form binds straight onto its controls.
/// </summary>
/// <remarks>
/// Thrown by the FluentValidation pipeline before a service method ever runs, so by the time
/// a service sees a DTO its shape is already guaranteed. Business-rule failures that depend on
/// database state ("this employee code is taken") are <see cref="ConflictException"/> or
/// <see cref="BusinessRuleException"/>, not this.
/// </remarks>
public sealed class ValidationException : SmartErpException
{
    private static readonly IReadOnlyDictionary<string, string[]> NoErrors =
        new Dictionary<string, string[]>();

    public ValidationException()
        : base("One or more validation errors occurred.")
    {
        Errors = NoErrors;
    }

    public ValidationException(IDictionary<string, string[]> errors)
        : base("One or more validation errors occurred.")
    {
        ArgumentNullException.ThrowIfNull(errors);
        Errors = new Dictionary<string, string[]>(errors);
    }

    /// <summary>Single-field convenience, for the rare hand-thrown case.</summary>
    public ValidationException(string propertyName, string errorMessage)
        : base("One or more validation errors occurred.")
    {
        Errors = new Dictionary<string, string[]>
        {
            [propertyName] = [errorMessage]
        };
    }

    /// <summary>Failures keyed by property name, camelCase to match the JSON the client sent.</summary>
    public IReadOnlyDictionary<string, string[]> Errors { get; }

    public override int StatusCode => 400;

    public override string ErrorCode => "VALIDATION_FAILED";
}
