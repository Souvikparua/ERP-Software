using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using Serilog;
using SmartERP.Common.Constants;
using SmartERP.Common.Models;

// Bootstrap logger, so a configuration failure produces a log line rather than an empty container.
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    builder.Host.UseSerilog((context, services, configuration) => configuration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .Enrich.WithMachineName()
        .Enrich.WithProperty("Service", "Gateway"));

    // -----------------------------------------------------------------------------------------
    // YARP. Routes and clusters live in appsettings under "ReverseProxy", so adding a service is
    // a configuration change, not a code change.
    // -----------------------------------------------------------------------------------------
    builder.Services
        .AddReverseProxy()
        .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

    // -----------------------------------------------------------------------------------------
    // Edge JWT validation.
    //
    // The gateway validates the token so an unauthenticated request never reaches a service. The
    // services validate it AGAIN, independently. That is not redundancy for its own sake: the
    // gateway is not a trust boundary from inside the Docker network, and a service that trusted
    // "the gateway already checked" would be wide open to anything else on that network.
    // -----------------------------------------------------------------------------------------
    var signingKey = builder.Configuration["Jwt:SigningKey"];
    if (string.IsNullOrWhiteSpace(signingKey) || Encoding.UTF8.GetByteCount(signingKey) < 32)
    {
        throw new InvalidOperationException(
            "Jwt:SigningKey is missing or shorter than 32 bytes. Set Jwt__SigningKey in the environment.");
    }

    builder.Services
        .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(options =>
        {
            options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = builder.Configuration["Jwt:Issuer"],
                ValidateAudience = true,
                ValidAudience = builder.Configuration["Jwt:Audience"],
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
                ValidateLifetime = true,
                ClockSkew = TimeSpan.FromSeconds(30),
                RoleClaimType = ErpClaimTypes.Role,
                NameClaimType = ErpClaimTypes.UserName
            };
            options.MapInboundClaims = false;
        });

    builder.Services.AddAuthorization(options =>
    {
        // Routes tagged with AuthorizationPolicy = "authenticated" in appsettings resolve to this.
        options.AddPolicy("authenticated", p => p.RequireAuthenticatedUser());
    });

    // -----------------------------------------------------------------------------------------
    // CORS. The SPA's only origin is the gateway, so this is the one place it is configured.
    // -----------------------------------------------------------------------------------------
    var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
    builder.Services.AddCors(options => options.AddPolicy("spa", policy => policy
        .WithOrigins(origins)
        .AllowAnyHeader()
        .AllowAnyMethod()
        .AllowCredentials()
        // A response header the browser receives is NOT readable by JavaScript unless it is
        // exposed here. Retry-After was being set on every 429 and silently discarded by CORS, so
        // the SPA could only say "wait a minute" instead of "wait 60 seconds". Same for the
        // correlation id, which is the one value a user can quote in a bug report.
        .WithExposedHeaders(ErpHeaders.CorrelationId, ErpHeaders.TraceId, "Retry-After")));

    // -----------------------------------------------------------------------------------------
    // Rate limiting. Login is the endpoint an attacker hammers; the account lockout in Identity
    // stops them guessing one account's password, and this stops them spraying one password across
    // every account.
    // -----------------------------------------------------------------------------------------
    builder.Services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

        // A bare 429 with no body is worse than useless to a client. Every other endpoint returns
        // an ApiResponse, so the SPA unwraps `body.message` - and on an empty 429 it falls through
        // to its default, telling a user with the CORRECT password that it is wrong. They retype
        // it, hit the limiter again, and conclude the product is broken.
        //
        // Emit the same envelope, plus Retry-After so the client can say how long to wait.
        options.OnRejected = async (context, cancellationToken) =>
        {
            context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            context.HttpContext.Response.ContentType = "application/json";

            var seconds = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter)
                ? (int)retryAfter.TotalSeconds
                : 60;

            context.HttpContext.Response.Headers.RetryAfter = seconds.ToString();

            await context.HttpContext.Response.WriteAsJsonAsync(
                ApiResponse.Fail($"Too many requests. Please wait {seconds} seconds and try again."),
                cancellationToken);
        };

        // "default" and "disable" are RESERVED policy names in YARP. Registering one of them and
        // then naming it in a route's RateLimiterPolicy makes the proxy refuse to load its config
        // at startup - so the names here are "auth" and "standard".
        options.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(
            // Partition on the socket's remote address, never on X-Forwarded-For: that header is
            // attacker-controlled, and partitioning on it lets one client mint unlimited buckets.
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

        options.AddPolicy("standard", context => RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 300,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
    });

    builder.Services.AddHealthChecks();

    var app = builder.Build();

    // The gateway mints the correlation id when the client did not, then YARP forwards the header
    // downstream. One user action, one id, across every process it touches.
    app.Use(async (context, next) =>
    {
        var correlationId = context.Request.Headers[ErpHeaders.CorrelationId].FirstOrDefault();

        if (string.IsNullOrWhiteSpace(correlationId) || correlationId.Length > 64)
        {
            correlationId = Guid.NewGuid().ToString("N");
            context.Request.Headers[ErpHeaders.CorrelationId] = correlationId;
        }

        context.Response.OnStarting(() =>
        {
            context.Response.Headers[ErpHeaders.CorrelationId] = correlationId!;
            return Task.CompletedTask;
        });

        using (Serilog.Context.LogContext.PushProperty("CorrelationId", correlationId))
        {
            await next();
        }
    });

    app.UseSerilogRequestLogging(options => options.GetLevel = (http, _, ex) =>
        ex is not null ? Serilog.Events.LogEventLevel.Error
        : http.Request.Path.StartsWithSegments("/health") ? Serilog.Events.LogEventLevel.Verbose
        : Serilog.Events.LogEventLevel.Information);

    app.UseCors("spa");
    app.UseRateLimiter();
    app.UseAuthentication();
    app.UseAuthorization();

    app.MapHealthChecks("/health/live");
    app.MapHealthChecks("/health/ready");

    app.MapGet("/", () => Results.Ok(new
    {
        service = "SmartERP Gateway",
        status = "up",
        routes = new[] { "/api/auth", "/api/users" }
    }));

    app.MapReverseProxy();

    Log.Information("SmartERP Gateway starting in {Environment}", app.Environment.EnvironmentName);
    await app.RunAsync();
    return 0;
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "SmartERP Gateway failed to start");
    return 1;
}
finally
{
    await Log.CloseAndFlushAsync();
}
