using Serilog.Context;
using SmartERP.Common.Constants;

namespace SmartERP.Identity.Api.Middleware;

/// <summary>
/// Adopts the caller's <c>X-Correlation-Id</c> or mints one, pushes it into the Serilog context,
/// and echoes it on the response.
/// </summary>
/// <remarks>
/// One user action crosses the gateway, this service, RabbitMQ and however many consumers. Without a
/// single id threaded through all of them, correlating a failed invoice with the stock exception that
/// caused it is archaeology. With it, one Serilog query returns the whole story.
/// </remarks>
public sealed class CorrelationIdMiddleware
{
    /// <summary>
    /// Guards against a client stuffing a megabyte into the header, which would then be written to
    /// every log line for the request.
    /// </summary>
    private const int MaxCorrelationIdLength = 64;

    private readonly RequestDelegate _next;

    public CorrelationIdMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = Resolve(context);

        context.Items[ErpHeaders.CorrelationId] = correlationId;

        // Echoed before the response body is written; setting a header after that throws.
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[ErpHeaders.CorrelationId] = correlationId;
            context.Response.Headers[ErpHeaders.TraceId] = context.TraceIdentifier;
            return Task.CompletedTask;
        });

        // Every log line emitted inside this scope carries CorrelationId, including from services
        // that never heard of HttpContext.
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

        // The value ends up in log files and, downstream, in message headers. Anything outside this
        // set is either a mistake or an attempt at log injection.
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
