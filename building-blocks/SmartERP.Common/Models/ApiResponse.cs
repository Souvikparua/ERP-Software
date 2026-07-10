using System.Text.Json.Serialization;

namespace SmartERP.Common.Models;

/// <summary>
/// The single envelope every SmartERP endpoint returns, success or failure.
/// </summary>
/// <remarks>
/// <para>
/// A uniform shape means the Angular <c>HttpInterceptor</c> has exactly one contract to unwrap and
/// one place to surface errors as toasts, rather than sniffing at each response. The HTTP status code
/// still carries the semantics (404 is a 404); this envelope carries the human- and machine-readable
/// detail alongside it.
/// </para>
/// <para>
/// <see cref="Errors"/> is keyed by field name so Reactive Forms can bind server-side validation
/// failures straight onto the offending control.
/// </para>
/// </remarks>
public class ApiResponse
{
    /// <summary>True when the request did what the caller asked.</summary>
    public bool Success { get; init; }

    /// <summary>A message safe to show a user. Never contains a stack trace or SQL.</summary>
    public string Message { get; init; } = string.Empty;

    /// <summary>
    /// Field-level validation failures, keyed by the DTO property name in camelCase
    /// (<c>emailAddress</c>), so the client can map them onto form controls.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IDictionary<string, string[]>? Errors { get; init; }

    /// <summary>
    /// Correlates this response with the log entries it produced. When a user reports
    /// "it failed at 14:32", this is the value that finds the exception.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TraceId { get; init; }

    public static ApiResponse Ok(string message = "Request completed successfully.") =>
        new() { Success = true, Message = message };

    public static ApiResponse Fail(string message, string? traceId = null) =>
        new() { Success = false, Message = message, TraceId = traceId };

    public static ApiResponse Invalid(
        IDictionary<string, string[]> errors,
        string message = "One or more validation errors occurred.",
        string? traceId = null) =>
        new() { Success = false, Message = message, Errors = errors, TraceId = traceId };
}

/// <summary>
/// An <see cref="ApiResponse"/> carrying a payload.
/// </summary>
/// <typeparam name="T">The DTO returned to the caller. Never a domain entity.</typeparam>
public sealed class ApiResponse<T> : ApiResponse
{
    /// <summary>
    /// The payload. Null on failure - callers should branch on <see cref="ApiResponse.Success"/>
    /// rather than null-checking this.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public T? Data { get; init; }

    public static ApiResponse<T> Ok(T data, string message = "Request completed successfully.") =>
        new() { Success = true, Message = message, Data = data };

    public static new ApiResponse<T> Fail(string message, string? traceId = null) =>
        new() { Success = false, Message = message, TraceId = traceId };

    public static new ApiResponse<T> Invalid(
        IDictionary<string, string[]> errors,
        string message = "One or more validation errors occurred.",
        string? traceId = null) =>
        new() { Success = false, Message = message, Errors = errors, TraceId = traceId };
}
