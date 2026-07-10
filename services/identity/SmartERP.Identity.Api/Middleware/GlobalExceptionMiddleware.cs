using System.Text.Json;
using FluentValidation;
using SmartERP.Common.Exceptions;
using SmartERP.Common.Models;
using ValidationException = SmartERP.Common.Exceptions.ValidationException;

namespace SmartERP.Identity.Api.Middleware;

/// <summary>
/// Turns every unhandled exception into an <see cref="ApiResponse"/> with the right status code.
/// </summary>
/// <remarks>
/// <para>
/// The one rule: <b>an expected failure tells the user what went wrong; an unexpected one tells them
/// nothing.</b> A <see cref="SmartErpException"/> carries a message the domain wrote for a human, and
/// a status code it chose. Anything else is a bug or an outage, and its message is for the log only -
/// <c>Object reference not set to an instance of an object</c> helps no user, and a SQL error text
/// naming a table and column helps an attacker.
/// </para>
/// <para>
/// Every 500 carries a <c>traceId</c> that also appears in the log line, so "it broke at 14:32" turns
/// into a single Serilog query.
/// </para>
/// </remarks>
public sealed class GlobalExceptionMiddleware
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionMiddleware> _logger;
    private readonly IHostEnvironment _environment;

    public GlobalExceptionMiddleware(
        RequestDelegate next,
        ILogger<GlobalExceptionMiddleware> logger,
        IHostEnvironment environment)
    {
        _next = next;
        _logger = logger;
        _environment = environment;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            await HandleAsync(context, ex);
        }
    }

    private async Task HandleAsync(HttpContext context, Exception exception)
    {
        var traceId = context.TraceIdentifier;

        if (context.Response.HasStarted)
        {
            // Too late to change the status code or the body. Log it and let the connection die,
            // rather than throwing a second exception on top of the first.
            _logger.LogError(exception, "Exception after the response started. TraceId {TraceId}", traceId);
            return;
        }

        var (status, response) = Map(exception, traceId);

        // Client disconnects are not errors. Logging them at Error level trains people to ignore
        // the error log, which is how a real failure goes unnoticed for a week.
        if (exception is OperationCanceledException && context.RequestAborted.IsCancellationRequested)
        {
            _logger.LogInformation("Request cancelled by the client. TraceId {TraceId}", traceId);
            context.Response.StatusCode = 499; // nginx's "client closed request"
            return;
        }

        if (status >= 500)
        {
            _logger.LogError(exception,
                "Unhandled exception on {Method} {Path}. TraceId {TraceId}",
                context.Request.Method, context.Request.Path, traceId);
        }
        else
        {
            // Expected failures at Warning: a wrong password is not an incident, but a thousand of
            // them in a minute is, and you want them in the log to see that.
            _logger.LogWarning(
                "{ExceptionType} on {Method} {Path}: {Message}. TraceId {TraceId}",
                exception.GetType().Name, context.Request.Method, context.Request.Path,
                exception.Message, traceId);
        }

        context.Response.Clear();
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/json";

        await context.Response.WriteAsync(JsonSerializer.Serialize(response, Json));
    }

    private (int Status, ApiResponse Body) Map(Exception exception, string traceId) => exception switch
    {
        ValidationException ex =>
            (ex.StatusCode, ApiResponse.Invalid(ex.Errors.ToDictionary(e => e.Key, e => e.Value), ex.Message, traceId)),

        // FluentValidation throws its own type when a validator is invoked directly rather than
        // through the filter. Same shape, same 400.
        FluentValidation.ValidationException ex =>
            (400, ApiResponse.Invalid(ToErrorDictionary(ex), "One or more validation errors occurred.", traceId)),

        // Everything deriving from SmartErpException carries its own status and code. The middleware
        // never switches on the concrete type, so a new exception slots in without touching this file.
        SmartErpException ex => (ex.StatusCode, ApiResponse.Fail(ex.Message, traceId)),

        // 401 is the framework's job (the JWT handler writes it), but an explicit throw lands here.
        UnauthorizedAccessException => (401, ApiResponse.Fail("Authentication is required.", traceId)),

        _ => (500, ApiResponse.Fail(
            _environment.IsDevelopment()
                // In Development the real message is worth more than the secrecy.
                ? $"{exception.GetType().Name}: {exception.Message}"
                : "An unexpected error occurred. Quote the trace id when reporting this.",
            traceId))
    };

    private static Dictionary<string, string[]> ToErrorDictionary(FluentValidation.ValidationException exception) =>
        exception.Errors
            .GroupBy(e => ToCamelCase(e.PropertyName))
            .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());

    /// <summary>
    /// <c>UserNameOrEmail</c> becomes <c>userNameOrEmail</c>, matching the JSON the client sent and
    /// the control name in its Reactive Form.
    /// </summary>
    private static string ToCamelCase(string propertyName) =>
        string.IsNullOrEmpty(propertyName) || char.IsLower(propertyName[0])
            ? propertyName
            : char.ToLowerInvariant(propertyName[0]) + propertyName[1..];
}
