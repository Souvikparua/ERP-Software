using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartERP.Common.Abstractions;
using SmartERP.EventBus;
using SmartERP.Identity.Application.Abstractions;
using SmartERP.Identity.Infrastructure.Persistence;
using SmartERP.Identity.Infrastructure.Persistence.Interceptors;
using SmartERP.Identity.Infrastructure.Persistence.Repositories;
using SmartERP.Identity.Infrastructure.Security;

namespace SmartERP.Identity.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddIdentityInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        string environmentName)
    {
        // ---- Options, validated at startup rather than at first use -------------------------
        // A missing signing key should stop the container, loudly, on boot - not surface as a 500
        // on the first login attempt at 09:00 on Monday.
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .Validate(o => TryValidate(o, environmentName, out _), "Jwt configuration is invalid.")
            .ValidateOnStart();

        services.Configure<SeedOptions>(configuration.GetSection(SeedOptions.SectionName));

        // Fail fast with the real message, before the DI container's generic one.
        var jwt = new JwtOptions();
        configuration.GetSection(JwtOptions.SectionName).Bind(jwt);
        jwt.Validate(environmentName);

        // ---- Clock ---------------------------------------------------------------------------
        services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();

        // ---- Persistence ---------------------------------------------------------------------
        services.AddScoped<AuditingInterceptor>();
        services.AddScoped<TenantInterceptor>();

        var connectionString = configuration.GetConnectionString("IdentityDb")
            ?? throw new InvalidOperationException(
                "ConnectionStrings:IdentityDb is not configured. Set ConnectionStrings__IdentityDb.");

        services.AddDbContext<IdentityDbContext>((sp, options) =>
        {
            options.UseSqlServer(connectionString, sql =>
            {
                sql.EnableRetryOnFailure(
                    maxRetryCount: 5,
                    maxRetryDelay: TimeSpan.FromSeconds(10),
                    // Deadlock victim (1205) and the transient Azure/container startup codes.
                    errorNumbersToAdd: null);

                sql.MigrationsHistoryTable("__EFMigrationsHistory", "auth");
                sql.CommandTimeout(30);
            });

            options.AddInterceptors(
                sp.GetRequiredService<AuditingInterceptor>(),
                sp.GetRequiredService<TenantInterceptor>());

            // Query splitting off by default: Identity's includes are shallow (user -> roles), and a
            // split query here would cost two round trips to save a small cartesian product.
        });

        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IdentityDbSeeder>();

        // ---- Security -------------------------------------------------------------------------
        services.AddSingleton<IPasswordHasher, BCryptPasswordHasher>();
        services.AddScoped<ITokenService, JwtTokenService>();

        // ---- Messaging ------------------------------------------------------------------------
        // Identity publishes and consumes nothing, so no consumers are registered. The outbox still
        // lives in IdentityDbContext, so UserCreated commits with the row that caused it.
        services.AddSmartErpEventBus<IdentityDbContext>(configuration, environmentName);

        return services;
    }

    private static bool TryValidate(JwtOptions options, string environmentName, out string? error)
    {
        try
        {
            options.Validate(environmentName);
            error = null;
            return true;
        }
        catch (InvalidOperationException ex)
        {
            error = ex.Message;
            return false;
        }
    }
}
