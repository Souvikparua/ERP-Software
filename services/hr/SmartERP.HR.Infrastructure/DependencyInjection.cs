using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartERP.Common.Abstractions;
using SmartERP.EventBus;
using SmartERP.HR.Application.Abstractions;
using SmartERP.HR.Infrastructure.Messaging;
using SmartERP.HR.Infrastructure.Persistence;
using SmartERP.HR.Infrastructure.Persistence.Interceptors;
using SmartERP.HR.Infrastructure.Persistence.Repositories;

namespace SmartERP.HR.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddHrInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        string environmentName)
    {
        services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();

        services.AddScoped<AuditingInterceptor>();
        services.AddScoped<TenantInterceptor>();

        // Service-scoped connection-string key (ADR-003), even though it currently points at the
        // shared Erp database like every other service's.
        var connectionString = configuration.GetConnectionString("HrDb")
            ?? throw new InvalidOperationException(
                "ConnectionStrings:HrDb is not configured. Set ConnectionStrings__HrDb.");

        services.AddDbContext<HrDbContext>((sp, options) =>
        {
            options.UseSqlServer(connectionString, sql =>
            {
                sql.EnableRetryOnFailure(maxRetryCount: 5, maxRetryDelay: TimeSpan.FromSeconds(10), errorNumbersToAdd: null);
                sql.MigrationsHistoryTable("__EFMigrationsHistory", "hr");
                sql.CommandTimeout(30);
            });

            options.AddInterceptors(
                sp.GetRequiredService<AuditingInterceptor>(),
                sp.GetRequiredService<TenantInterceptor>());
        });

        services.AddScoped<IDepartmentRepository, DepartmentRepository>();
        services.AddScoped<IDesignationRepository, DesignationRepository>();
        services.AddScoped<IEmployeeRepository, EmployeeRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<HrDbSeeder>();

        // HR both consumes (UserCreated) and is ready to publish. The consumer is registered here;
        // MassTransit's inbox (from the EF outbox) deduplicates redeliveries on MessageId.
        services.AddSmartErpEventBus<HrDbContext>(configuration, environmentName, bus =>
        {
            bus.AddConsumer<UserCreatedConsumer>();
        });

        return services;
    }
}
