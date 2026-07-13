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
using SmartERP.HR.Api.Filters;
using SmartERP.HR.Api.Middleware;
using SmartERP.HR.Api.Services;
using SmartERP.HR.Application;
using SmartERP.HR.Infrastructure;
using SmartERP.HR.Infrastructure.Persistence;

Log.Logger = new LoggerConfiguration().MinimumLevel.Information().WriteTo.Console().CreateBootstrapLogger();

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
        .Enrich.WithProperty("Service", "HR"));

    builder.Services.AddHttpContextAccessor();
    builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
    builder.Services.AddScoped<ICurrentTenant, HttpCurrentTenant>();

    builder.Services.AddHrApplication();
    builder.Services.AddHrInfrastructure(builder.Configuration, environmentName);

    builder.Services
        .AddControllers(options => options.Filters.Add<ValidationFilter>())
        .AddJsonOptions(options =>
        {
            options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
            options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        });

    builder.Services.Configure<Microsoft.AspNetCore.Mvc.ApiBehaviorOptions>(
        options => options.SuppressModelStateInvalidFilter = true);

    // ---- JWT: HR VALIDATES tokens Identity signed; it never issues one ----------------------
    var signingKey = builder.Configuration["Jwt:SigningKey"];
    if (string.IsNullOrWhiteSpace(signingKey) || Encoding.UTF8.GetByteCount(signingKey) < 32)
    {
        throw new InvalidOperationException(
            "Jwt:SigningKey is missing or under 32 bytes. It must be byte-identical to Identity's key.");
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
                NameClaimType = ErpClaimTypes.UserName,
            };
            options.MapInboundClaims = false;
        });

    builder.Services.AddAuthorization();

    var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
    builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
    {
        if (allowedOrigins.Length == 0) return;
        policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod()
            .WithExposedHeaders(ErpHeaders.CorrelationId, ErpHeaders.TraceId);
    }));

    builder.Services.AddHealthChecks().AddDbContextCheck<HrDbContext>("hr-db", tags: ["ready"]);

    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(options =>
    {
        options.SwaggerDoc("v1", new OpenApiInfo { Title = "SmartERP HR API", Version = "v1", Description = "Departments, designations and employees." });
        options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
        {
            Name = "Authorization",
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            In = ParameterLocation.Header,
            Description = "Paste the accessToken from the Identity login. Swagger adds 'Bearer '.",
        });
        options.AddSecurityRequirement(new OpenApiSecurityRequirement
        {
            [new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } }] = Array.Empty<string>(),
        });
        var xml = Path.Combine(AppContext.BaseDirectory, "SmartERP.HR.Api.xml");
        if (File.Exists(xml)) options.IncludeXmlComments(xml);
    });

    var app = builder.Build();

    app.UseMiddleware<CorrelationIdMiddleware>();
    app.UseMiddleware<GlobalExceptionMiddleware>();

    app.UseSerilogRequestLogging(options => options.GetLevel = (http, _, ex) =>
        ex is not null ? Serilog.Events.LogEventLevel.Error
        : http.Response.StatusCode >= 500 ? Serilog.Events.LogEventLevel.Error
        : http.Request.Path.StartsWithSegments("/health") ? Serilog.Events.LogEventLevel.Verbose
        : Serilog.Events.LogEventLevel.Information);

    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI(o => { o.SwaggerEndpoint("/swagger/v1/swagger.json", "SmartERP HR v1"); o.DocumentTitle = "SmartERP HR API"; });
    }

    app.UseCors();
    app.UseAuthentication();
    app.UseAuthorization();
    app.MapControllers();

    app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
    app.MapHealthChecks("/health/ready", new HealthCheckOptions
    {
        Predicate = check => check.Tags.Contains("ready"),
        ResponseWriter = UIResponseWriter.WriteHealthCheckUIResponse,
    });

    await MigrateAndSeedAsync(app);

    Log.Information("SmartERP HR starting in {Environment}", environmentName);
    await app.RunAsync();
    return 0;
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "SmartERP HR failed to start");
    return 1;
}
finally
{
    await Log.CloseAndFlushAsync();
}

// Migrate + seed in Development only, for the same reasons as Identity (replicas racing a migration
// in production is not a thing you want; real deployments run the idempotent script separately).
static async Task MigrateAndSeedAsync(WebApplication app)
{
    if (!app.Environment.IsDevelopment())
    {
        Log.Information("Not Development: skipping automatic migration and seeding.");
        return;
    }

    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<HrDbContext>();

    Log.Information("Applying migrations to the hr schema...");
    await db.Database.MigrateAsync();

    await scope.ServiceProvider.GetRequiredService<HrDbSeeder>().SeedAsync();
    Log.Information("HR database is ready.");
}

/// <summary>Exposed so integration tests can use <c>WebApplicationFactory&lt;Program&gt;</c>.</summary>
public partial class Program;
