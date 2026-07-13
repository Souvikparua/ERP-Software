using System.Text.Json.Serialization;
using HealthChecks.UI.Client;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Models;
using Serilog;
using SmartERP.Common.Constants;
using SmartERP.HR.Application;
using SmartERP.HR.Infrastructure;
using SmartERP.HR.Infrastructure.Persistence;
using SmartERP.Web;
using SmartERP.Web.Filters;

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

    // Shared web plumbing (SmartERP.Web): current user + tenant over HttpContext, and JWT VALIDATION
    // of the token Identity signed. HR never issues a token.
    builder.Services.AddSmartErpHttpContext();
    builder.Services.AddSmartErpJwtValidation(builder.Configuration, requireHttps: !builder.Environment.IsDevelopment());
    builder.Services.AddAuthorization();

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
            Name = "Authorization", Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT",
            In = ParameterLocation.Header, Description = "Paste the accessToken from the Identity login.",
        });
        options.AddSecurityRequirement(new OpenApiSecurityRequirement
        {
            [new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } }] = Array.Empty<string>(),
        });
        var xml = Path.Combine(AppContext.BaseDirectory, "SmartERP.HR.Api.xml");
        if (File.Exists(xml)) options.IncludeXmlComments(xml);
    });

    var app = builder.Build();

    // Correlation id -> global exception handler -> request logging, in that order.
    app.UseSmartErpRequestPipeline();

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

// Migrate + seed in Development only.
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
