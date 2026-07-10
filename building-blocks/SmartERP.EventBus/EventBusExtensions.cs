using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SmartERP.EventBus.Publishing;

namespace SmartERP.EventBus;

/// <summary>
/// One call wires a service into the SmartERP message bus.
/// </summary>
public static class EventBusExtensions
{
    /// <summary>
    /// Registers MassTransit, the transactional outbox against <typeparamref name="TDbContext"/>,
    /// and <see cref="IEventPublisher"/>.
    /// </summary>
    /// <typeparam name="TDbContext">
    /// The service's own DbContext. It must call <c>AddOutboxAndInboxEntities()</c> from
    /// <c>OutboxModelBuilderExtensions</c> in <c>OnModelCreating</c>, or the outbox tables will not
    /// exist and every publish will throw at runtime.
    /// </typeparam>
    /// <param name="services">The service collection being built.</param>
    /// <param name="configuration">Root configuration; the <c>EventBus</c> section is read from it.</param>
    /// <param name="environmentName">
    /// ASP.NET Core environment name. Passed explicitly rather than read from
    /// <c>IHostEnvironment</c> so that this building block takes no dependency on the hosting stack,
    /// and so a test can assert the Production guard rails without setting an environment variable.
    /// </param>
    /// <param name="configureConsumers">
    /// Register this service's consumers here. Left null for a service that only publishes
    /// (Identity) and supplied for one that projects (Reporting).
    /// </param>
    /// <returns>The same <paramref name="services"/>, for chaining.</returns>
    /// <remarks>
    /// <para><b>Ordering matters.</b> <c>AddEntityFrameworkOutbox</c> must be configured before
    /// <c>UsingRabbitMq</c>, and <c>UseBusOutbox()</c> is what makes <c>IPublishEndpoint</c> write
    /// to the outbox table instead of straight to the broker. Omit it and everything still compiles,
    /// still appears to work, and quietly loses events whenever a transaction rolls back after a
    /// publish. This is the single most common way to get an outbox wrong.</para>
    /// </remarks>
    public static IServiceCollection AddSmartErpEventBus<TDbContext>(
        this IServiceCollection services,
        IConfiguration configuration,
        string environmentName,
        Action<IBusRegistrationConfigurator>? configureConsumers = null)
        where TDbContext : DbContext
    {
        var options = new EventBusOptions();
        configuration.GetSection(EventBusOptions.SectionName).Bind(options);
        options.Validate(environmentName);

        services.Configure<EventBusOptions>(configuration.GetSection(EventBusOptions.SectionName));

        if (!options.Enabled)
        {
            services.TryAddScoped<IEventPublisher, NoOpEventPublisher>();
            return services;
        }

        services.AddMassTransit(bus =>
        {
            // Queue names become `invoice-raised` rather than the assembly-qualified default,
            // which is what you want to see in the RabbitMQ management UI at 2am.
            bus.SetKebabCaseEndpointNameFormatter();

            // The outbox. Domain rows and outbox rows share one transaction; a delivery service
            // drains the table afterwards and marks rows sent. Delivery is at-least-once, so the
            // inbox deduplicates on MessageId for consumers.
            bus.AddEntityFrameworkOutbox<TDbContext>(outbox =>
            {
                // UseSqlServer() installs the SQL Server lock-statement provider, which is what
                // lets a delivery service claim outbox rows with UPDLOCK/ROWLOCK and reclaim rows
                // whose previous claimant died mid-flight.
                outbox.UseSqlServer();
                outbox.UseBusOutbox();
                outbox.QueryDelay = TimeSpan.FromSeconds(options.OutboxQueryDelaySeconds);
                outbox.DuplicateDetectionWindow = TimeSpan.FromMinutes(30);
            });

            configureConsumers?.Invoke(bus);

            if (options.Transport == EventBusTransport.InMemory)
            {
                bus.UsingInMemory((context, cfg) =>
                {
                    cfg.UseMessageRetry(r => r.Interval(
                        options.RetryCount,
                        TimeSpan.FromSeconds(options.RetryIntervalSeconds)));
                    cfg.ConfigureEndpoints(context);
                });
            }
            else
            {
                bus.UsingRabbitMq((context, cfg) =>
                {
                    cfg.Host(options.Host, (ushort)options.Port, options.VirtualHost, host =>
                    {
                        host.Username(options.Username);
                        host.Password(options.Password);
                    });

                    // Retry the transient (deadlock, failover). Give up on the deterministic and
                    // let it land in `_error` where a human can look at it.
                    cfg.UseMessageRetry(r => r.Interval(
                        options.RetryCount,
                        TimeSpan.FromSeconds(options.RetryIntervalSeconds)));

                    // Back off an endpoint that is failing wholesale rather than hammering a
                    // database that is already on the floor.
                    cfg.UseCircuitBreaker(cb =>
                    {
                        cb.TrackingPeriod = TimeSpan.FromMinutes(1);
                        cb.TripThreshold = 15;      // percent of failing messages
                        cb.ActiveThreshold = 10;    // minimum messages before the breaker can trip
                        cb.ResetInterval = TimeSpan.FromMinutes(5);
                    });

                    cfg.ConfigureEndpoints(context);
                });
            }
        });

        services.TryAddScoped<IEventPublisher, MassTransitEventPublisher>();

        return services;
    }
}
