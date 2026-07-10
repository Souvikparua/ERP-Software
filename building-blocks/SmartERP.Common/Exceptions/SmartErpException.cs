namespace SmartERP.Common.Exceptions;

/// <summary>
/// Base for every exception SmartERP throws on purpose.
/// </summary>
/// <remarks>
/// <para>
/// The distinction that matters: an exception deriving from this type is an <em>expected</em>
/// outcome the domain knows how to describe ("invoice already paid"). Anything else - a
/// <see cref="NullReferenceException"/>, a SQL timeout - is a bug or an outage, and the global
/// exception middleware treats the two very differently. Expected exceptions become a 4xx with
/// <see cref="Exception.Message"/> shown to the user; everything else becomes a 500 with a generic message
/// and a logged stack trace, because <c>Object reference not set to an instance of an object</c>
/// tells a warehouse clerk nothing and tells an attacker something.
/// </para>
/// <para>
/// Never catch this base type to swallow it. Catch the specific subtype, or let it reach the
/// middleware.
/// </para>
/// </remarks>
public abstract class SmartErpException : Exception
{
    protected SmartErpException(string message) : base(message)
    {
    }

    protected SmartErpException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>
    /// The HTTP status this exception maps to. The middleware reads it rather than switching
    /// on the concrete type, so a new exception type slots in without touching the middleware.
    /// </summary>
    public abstract int StatusCode { get; }

    /// <summary>
    /// A stable, machine-readable code the Angular client can branch on
    /// (<c>INSUFFICIENT_STOCK</c>) without string-matching <see cref="Exception.Message"/>,
    /// which is free to change or be translated.
    /// </summary>
    public abstract string ErrorCode { get; }
}
