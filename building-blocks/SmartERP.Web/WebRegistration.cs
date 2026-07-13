using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Serilog;
using Serilog.Events;
using SmartERP.Common.Abstractions;
using SmartERP.Common.Constants;
using SmartERP.Web.Http;
using SmartERP.Web.Middleware;

namespace SmartERP.Web;

/// <summary>
/// One-call wiring for the web plumbing every SmartERP API shares, so a service's <c>Program.cs</c>
/// carries only what makes it different.
/// </summary>
public static class WebRegistration
{
    /// <summary>Registers <see cref="ICurrentUser"/> and <see cref="ICurrentTenant"/> over HttpContext.</summary>
    public static IServiceCollection AddSmartErpHttpContext(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        services.AddScoped<ICurrentTenant, HttpCurrentTenant>();
        return services;
    }

    /// <summary>
    /// Configures JWT bearer VALIDATION from the <c>Jwt</c> configuration section.
    /// </summary>
    /// <remarks>
    /// For services that validate the token Identity signs (HR, Inventory, ...). Identity itself signs
    /// and so keeps its own richer setup. Fails fast if the signing key is missing or too short - a
    /// short HMAC key is zero-padded and brute-forceable offline against any observed token.
    /// </remarks>
    public static IServiceCollection AddSmartErpJwtValidation(
        this IServiceCollection services, IConfiguration configuration, bool requireHttps)
    {
        var signingKey = configuration["Jwt:SigningKey"];
        if (string.IsNullOrWhiteSpace(signingKey) || Encoding.UTF8.GetByteCount(signingKey) < 32)
        {
            throw new InvalidOperationException(
                "Jwt:SigningKey is missing or under 32 bytes. It must be byte-identical to Identity's key.");
        }

        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.RequireHttpsMetadata = requireHttps;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = configuration["Jwt:Issuer"],
                    ValidateAudience = true,
                    ValidAudience = configuration["Jwt:Audience"],
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
                    ValidateLifetime = true,

                    // The default is FIVE MINUTES, which silently turns a 15-minute access token into
                    // a 20-minute one. Containers share the host clock.
                    ClockSkew = TimeSpan.FromSeconds(30),

                    // Short claim names to keep the token small; tell the handler, or [Authorize(Roles)]
                    // and User.IsInRole() silently never match.
                    RoleClaimType = ErpClaimTypes.Role,
                    NameClaimType = ErpClaimTypes.UserName,
                };
                options.MapInboundClaims = false;
            });

        return services;
    }

    /// <summary>
    /// The front of the pipeline: correlation id first (so every later log line is correlated), then
    /// the global exception handler (so it catches everything downstream), then request logging that
    /// keeps health-probe noise out of the log.
    /// </summary>
    public static IApplicationBuilder UseSmartErpRequestPipeline(this WebApplication app)
    {
        app.UseMiddleware<CorrelationIdMiddleware>();
        app.UseMiddleware<GlobalExceptionMiddleware>();

        app.UseSerilogRequestLogging(options => options.GetLevel = (http, _, ex) =>
            ex is not null ? LogEventLevel.Error
            : http.Response.StatusCode >= 500 ? LogEventLevel.Error
            : http.Request.Path.StartsWithSegments("/health") ? LogEventLevel.Verbose
            : LogEventLevel.Information);

        return app;
    }
}
