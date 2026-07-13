using System.Text.Json;
using SmartERP.Common.Constants;
using SmartERP.Common.Exceptions;
using SmartERP.Common.Models;
using Serilog.Context;
using ValidationException = SmartERP.Common.Exceptions.ValidationException;

namespace SmartERP.HR.Api.Middleware;

// Copied from Identity, unchanged in behaviour. Slated to move to a shared SmartERP.Web building
// block when the third service needs it - two duplicates is the point at which extraction stops
// being a guess.

/// <summary>Adopts or mints an X-Correlation-Id, threads it through logs, echoes it on the response.</summary>
public sealed class CorrelationIdMiddleware
{
    private const int MaxCorrelationIdLength = 64;
    private readonly RequestDelegate _next;

    public CorrelationIdMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = Resolve(context);
        context.Items[ErpHeaders.CorrelationId] = correlationId;

        context.Response.OnStarting(() =>
        {
            context.Response.Headers[ErpHeaders.CorrelationId] = correlationId;
            context.Response.Headers[ErpHeaders.TraceId] = context.TraceIdentifier;
            return Task.CompletedTask;
        });

        using (LogContext.PushProperty("CorrelationId", correlationId))
        using (LogContext.PushProperty("TraceId", context.TraceIdentifier))
        {
            await _next(context);
        }
    }

    private static string Resolve(HttpContext context)
    {
        var incoming = context.Request.Headers[ErpHeaders.CorrelationId].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(incoming) || incoming.Length > MaxCorrelationIdLength)
        {
            return Guid.NewGuid().ToString("N");
        }

        foreach (var c in incoming)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_'))
            {
                return Guid.NewGuid().ToString("N");
            }
        }

        return incoming;
    }
}

/// <summary>Turns every unhandled exception into an <see cref="ApiResponse"/> with the right status code.</summary>
public sealed class GlobalExceptionMiddleware
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionMiddleware> _logger;
    private readonly IHostEnvironment _environment;

    public GlobalExceptionMiddleware(RequestDelegate next, ILogger<GlobalExceptionMiddleware> logger, IHostEnvironment environment)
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
            context.Response.StatusCode = 499;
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
            _environment.IsDevelopment() ? $"{exception.GetType().Name}: {exception.Message}"
                : "An unexpected error occurred. Quote the trace id when reporting this.", traceId)),
    };

    private static Dictionary<string, string[]> ToErrorDictionary(FluentValidation.ValidationException exception) =>
        exception.Errors.GroupBy(e => ToCamelCase(e.PropertyName))
            .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());

    private static string ToCamelCase(string propertyName) =>
        string.IsNullOrEmpty(propertyName) || char.IsLower(propertyName[0])
            ? propertyName
            : char.ToLowerInvariant(propertyName[0]) + propertyName[1..];
}
