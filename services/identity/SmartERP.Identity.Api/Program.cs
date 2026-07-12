using System.Text;
using System.Text.Json.Serialization;
using HealthChecks.UI.Client;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Serilog;
using SmartERP.Common.Abstractions;
using SmartERP.Common.Constants;
using SmartERP.Identity.Api.Filters;
using SmartERP.Identity.Api.Middleware;
using SmartERP.Identity.Api.Services;
using SmartERP.Identity.Application;
using SmartERP.Identity.Infrastructure;
using SmartERP.Identity.Infrastructure.Persistence;
using SmartERP.Identity.Infrastructure.Security;

// Bootstrap logger: catches anything thrown while the real configuration is still being read.
// Without it, a bad connection string produces a silent non-zero exit and an empty container log.
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);
    var environmentName = builder.Environment.EnvironmentName;

    builder.Host.UseSerilog((context, services, configuration) => configuration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .Enrich.WithMachineName()
        .Enrich.WithThreadId()
        .Enrich.WithProperty("Service", "Identity"));

    // ---------------------------------------------------------------------------------------
    // Application composition
    // ---------------------------------------------------------------------------------------
    builder.Services.AddHttpContextAccessor();
    builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
    builder.Services.AddScoped<ICurrentTenant, HttpCurrentTenant>();

    builder.Services.AddIdentityApplication();
    builder.Services.AddIdentityInfrastructure(builder.Configuration, environmentName);

    // ---------------------------------------------------------------------------------------
    // MVC
    // ---------------------------------------------------------------------------------------
    builder.Services
        .AddControllers(options => options.Filters.Add<ValidationFilter>())
        .AddJsonOptions(options =>
        {
            options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
            // Enums cross the wire as names ("Dark"), not ordinals. Reordering an enum must not
            // silently change what an existing client means.
            options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        });

    // ASP.NET Core's own model-state filter would emit a ProblemDetails body and bypass our
    // ApiResponse envelope. ValidationFilter + GlobalExceptionMiddleware own the error shape.
    builder.Services.Configure<Microsoft.AspNetCore.Mvc.ApiBehaviorOptions>(
        options => options.SuppressModelStateInvalidFilter = true);

    // ---------------------------------------------------------------------------------------
    // Authentication and authorisation
    // ---------------------------------------------------------------------------------------
    var jwt = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()
              ?? throw new InvalidOperationException("The Jwt configuration section is missing.");

    builder.Services
        .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(options =>
        {
            options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
            options.SaveToken = false; // nothing needs the raw token after validation

            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = jwt.Issuer,
                ValidateAudience = true,
                ValidAudience = jwt.Audience,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
                ValidateLifetime = true,

                // The default is FIVE MINUTES, which silently turns a 15-minute access token into a
                // 20-minute one. Containers share the host clock.
                ClockSkew = TimeSpan.FromSeconds(jwt.ClockSkewSeconds),

                // Our claims are short ("role", "sub") to keep the token small. Tell the handler,
                // or [Authorize(Roles = ...)] and User.IsInRole() silently never match.
                RoleClaimType = ErpClaimTypes.Role,
                NameClaimType = ErpClaimTypes.UserName
            };

            // Stop the handler rewriting "sub" into the long WS-Federation nameidentifier URI.
            options.MapInboundClaims = false;
        });

    builder.Services.AddAuthorization(options =>
    {
        // Every policy in ErpPolicies.PolicyRoles, registered by iterating the table. Adding a
        // capability there makes it available in all seven services with no further wiring.
        foreach (var (policy, roles) in ErpPolicies.PolicyRoles)
        {
            options.AddPolicy(policy, p => p.RequireAuthenticatedUser().RequireRole(roles));
        }
    });

    // ---------------------------------------------------------------------------------------
    // CORS. The SPA reaches Identity through the gateway; direct access helps local debugging.
    // ---------------------------------------------------------------------------------------
    var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
    builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
    {
        if (allowedOrigins.Length == 0)
        {
            return;
        }

        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .WithExposedHeaders(ErpHeaders.CorrelationId, ErpHeaders.TraceId);
    }));

    // ---------------------------------------------------------------------------------------
    // Health checks. Compose gates dependent containers on these.
    // ---------------------------------------------------------------------------------------
    builder.Services.AddHealthChecks()
        .AddDbContextCheck<IdentityDbContext>("identity-db", tags: ["ready"]);

    // ---------------------------------------------------------------------------------------
    // Swagger
    // ---------------------------------------------------------------------------------------
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(options =>
    {
        options.SwaggerDoc("v1", new OpenApiInfo
        {
            Title = "SmartERP Identity API",
            Version = "v1",
            Description = "Authentication, users, roles and per-user preferences."
        });

        options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
        {
            Name = "Authorization",
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            In = ParameterLocation.Header,
            Description = "Paste the accessToken from POST /api/auth/login. Swagger adds the 'Bearer ' prefix."
        });

        options.AddSecurityRequirement(new OpenApiSecurityRequirement
        {
            [new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            }] = Array.Empty<string>()
        });

        var xml = Path.Combine(AppContext.BaseDirectory, "SmartERP.Identity.Api.xml");
        if (File.Exists(xml))
        {
            options.IncludeXmlComments(xml);
        }
    });

    var app = builder.Build();

    // ---------------------------------------------------------------------------------------
    // Pipeline. Order matters here more than anywhere else in the service.
    // ---------------------------------------------------------------------------------------

    // First, so that every log line - including the exception handler's - is correlated.
    app.UseMiddleware<CorrelationIdMiddleware>();

    // Second, so it catches everything downstream of it.
    app.UseMiddleware<GlobalExceptionMiddleware>();

    app.UseSerilogRequestLogging(options =>
    {
        options.MessageTemplate =
            "{RequestMethod} {RequestPath} responded {StatusCode} in {Elapsed:0.0000} ms";

        // Health probes fire every few seconds and would otherwise drown the log.
        options.GetLevel = (http, _, ex) =>
            ex is not null ? Serilog.Events.LogEventLevel.Error
            : http.Response.StatusCode >= 500 ? Serilog.Events.LogEventLevel.Error
            : http.Request.Path.StartsWithSegments("/health") ? Serilog.Events.LogEventLevel.Verbose
            : Serilog.Events.LogEventLevel.Information;
    });

    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI(o =>
        {
            o.SwaggerEndpoint("/swagger/v1/swagger.json", "SmartERP Identity v1");
            o.DocumentTitle = "SmartERP Identity API";
        });
    }

    // No UseHttpsRedirection: TLS terminates at the gateway (and, in production, at the ingress).
    // Redirecting inside the container would bounce the gateway's plain-HTTP call to a port that
    // is not listening.

    app.UseCors();
    app.UseAuthentication();
    app.UseAuthorization();

    app.MapControllers();

    // Liveness: is the process up? No dependencies. A failure here means restart the container.
    app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });

    // Readiness: can it serve traffic? Checks the database. Compose waits on this.
    app.MapHealthChecks("/health/ready", new HealthCheckOptions
    {
        Predicate = check => check.Tags.Contains("ready"),
        ResponseWriter = UIResponseWriter.WriteHealthCheckUIResponse
    });

    await MigrateAndSeedAsync(app);

    Log.Information("SmartERP Identity starting in {Environment}", environmentName);
    await app.RunAsync();
    return 0;
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "SmartERP Identity failed to start");
    return 1;
}
finally
{
    await Log.CloseAndFlushAsync();
}

// Applies migrations and seeds. Development only.
//
// Migrating on startup is convenient and wrong in production: N replicas race to apply the same
// migration, and the loser either crashes or half-applies it. Real deployments run the generated
// idempotent script as a separate step before the new version rolls out. Guarded rather than
// removed, because a one-command `docker compose up` is the entire point of the local experience.
static async Task MigrateAndSeedAsync(WebApplication app)
{
    if (!app.Environment.IsDevelopment())
    {
        Log.Information("Not Development: skipping automatic migration and seeding.");
        return;
    }

    using var scope = app.Services.CreateScope();
    var services = scope.ServiceProvider;

    var db = services.GetRequiredService<IdentityDbContext>();

    Log.Information("Applying migrations to SmartERP_Identity...");
    await db.Database.MigrateAsync();

    var seedOptions = services
        .GetRequiredService<Microsoft.Extensions.Options.IOptions<SeedOptions>>().Value;

    var seeder = services.GetRequiredService<IdentityDbSeeder>();
    await seeder.SeedAsync(seedOptions, app.Environment.EnvironmentName);

    Log.Information("Database is ready.");
}

/// <summary>Exposed so integration tests can use <c>WebApplicationFactory&lt;Program&gt;</c>.</summary>
public partial class Program;
