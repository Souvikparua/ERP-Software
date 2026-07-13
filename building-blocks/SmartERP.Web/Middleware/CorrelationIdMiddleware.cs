using Microsoft.AspNetCore.Http;
using Serilog.Context;
using SmartERP.Common.Constants;

namespace SmartERP.Web.Middleware;

/// <summary>
/// Adopts the caller's <c>X-Correlation-Id</c> or mints one, threads it through the Serilog context,
/// and echoes it (plus the trace id) on the response.
/// </summary>
/// <remarks>
/// One user action crosses the gateway, a service, RabbitMQ and however many consumers. Without a
/// single id threaded through all of them, correlating a failure with its cause is archaeology.
/// </remarks>
public sealed class CorrelationIdMiddleware
{
    /// <summary>Guards against a client stuffing a megabyte into the header, which would then be
    /// written to every log line for the request.</summary>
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

        // The value ends up in log files and in downstream message headers; anything outside this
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
