namespace SmartERP.Common.Exceptions;

/// <summary>
/// A domain invariant was violated: dispatching more units than the warehouse holds,
/// approving your own leave request, paying an invoice that is already settled.
/// Maps to <c>422 Unprocessable Entity</c>.
/// </summary>
/// <remarks>
/// <para>
/// 422 rather than 400: the request was syntactically valid and every field passed validation.
/// What failed was a rule that only the domain knows. The distinction is worth keeping - a 400
/// tells the client "you sent nonsense, fix the form", a 422 tells it "your input was fine but
/// the answer is no, and here is why".
/// </para>
/// <para>
/// <see cref="ErrorCode"/> is overridable here (unlike the other exception types) so the client
/// can react specifically - showing a "restock" call to action for <c>INSUFFICIENT_STOCK</c>
/// while merely toasting the message for everything else.
/// </para>
/// </remarks>
public sealed class BusinessRuleException : SmartErpException
{
    private const string DefaultErrorCode = "BUSINESS_RULE_VIOLATION";

    public BusinessRuleException(string message)
        : base(message)
    {
        ErrorCode = DefaultErrorCode;
    }

    /// <param name="message">Why the rule said no, phrased for the person reading the screen.</param>
    /// <param name="errorCode">Stable SCREAMING_SNAKE_CASE code for the client to branch on.</param>
    public BusinessRuleException(string message, string errorCode)
        : base(message)
    {
        ErrorCode = string.IsNullOrWhiteSpace(errorCode) ? DefaultErrorCode : errorCode;
    }

    public override int StatusCode => 422;

    public override string ErrorCode { get; }
}
