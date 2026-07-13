using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmartERP.Common.Exceptions;
using SmartERP.Common.Models;
using ValidationException = SmartERP.Common.Exceptions.ValidationException;

namespace SmartERP.Web.Middleware;

/// <summary>
/// Turns every unhandled exception into an <see cref="ApiResponse"/> with the right status code.
/// </summary>
/// <remarks>
/// The one rule: an expected failure tells the user what went wrong; an unexpected one tells them
/// nothing. A <see cref="SmartErpException"/> carries a message the domain wrote and a status it chose;
/// anything else is a bug or an outage, and its message is for the log only. Every 500 carries a
/// <c>traceId</c> that also appears in the log line, so "it broke at 14:32" becomes one Serilog query.
/// </remarks>
public sealed class GlobalExceptionMiddleware
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionMiddleware> _logger;
    private readonly IHostEnvironment _environment;

    public GlobalExceptionMiddleware(
        RequestDelegate next, ILogger<GlobalExceptionMiddleware> logger, IHostEnvironment environment)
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
            _logger.LogError(exception, "Exception after the response started. TraceId {TraceId}", traceId);
            return;
        }

        if (exception is OperationCanceledException && context.RequestAborted.IsCancellationRequested)
        {
            _logger.LogInformation("Request cancelled by the client. TraceId {TraceId}", traceId);
            context.Response.StatusCode = 499; // nginx "client closed request"
            return;
        }

        var (status, response) = Map(exception, traceId);

        if (status >= 500)
        {
            _logger.LogError(exception, "Unhandled exception on {Method} {Path}. TraceId {TraceId}",
                context.Request.Method, context.Request.Path, traceId);
        }
        else
        {
            _logger.LogWarning("{ExceptionType} on {Method} {Path}: {Message}. TraceId {TraceId}",
                exception.GetType().Name, context.Request.Method, context.Request.Path, exception.Message, traceId);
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
        FluentValidation.ValidationException ex =>
            (400, ApiResponse.Invalid(ToErrorDictionary(ex), "One or more validation errors occurred.", traceId)),
        SmartErpException ex => (ex.StatusCode, ApiResponse.Fail(ex.Message, traceId)),
        UnauthorizedAccessException => (401, ApiResponse.Fail("Authentication is required.", traceId)),
        _ => (500, ApiResponse.Fail(
            _environment.IsDevelopment()
                ? $"{exception.GetType().Name}: {exception.Message}"
                : "An unexpected error occurred. Quote the trace id when reporting this.",
            traceId)),
    };

    private static Dictionary<string, string[]> ToErrorDictionary(FluentValidation.ValidationException exception) =>
        exception.Errors.GroupBy(e => ToCamelCase(e.PropertyName))
            .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());

    private static string ToCamelCase(string propertyName) =>
        string.IsNullOrEmpty(propertyName) || char.IsLower(propertyName[0])
            ? propertyName
            : char.ToLowerInvariant(propertyName[0]) + propertyName[1..];
}
