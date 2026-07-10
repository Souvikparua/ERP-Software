using Microsoft.Extensions.Logging;
using SmartERP.Contracts;

namespace SmartERP.EventBus.Publishing;

/// <summary>
/// Swallows every event. Registered when <c>EventBus:Enabled</c> is false.
/// </summary>
/// <remarks>
/// <para>
/// Useful for running a service to apply migrations, and for integration tests that exercise a
/// controller without standing up a broker.
/// </para>
/// <para>
/// It logs at <b>Warning</b>, not Debug. A no-op publisher in a system that expects events is a
/// silent, total failure of every downstream projection - the dashboard just quietly stops
/// updating. If this thing is running, the logs should be shouting about it.
/// <see cref="EventBusOptions.Validate"/> additionally refuses to let it start in Staging or
/// Production at all.
/// </para>
/// </remarks>
internal sealed class NoOpEventPublisher : IEventPublisher
{
    private readonly ILogger<NoOpEventPublisher> _logger;

    public NoOpEventPublisher(ILogger<NoOpEventPublisher> logger) => _logger = logger;

    public Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken = default)
        where TEvent : IntegrationEvent
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        _logger.LogWarning(
            "Event bus is DISABLED. Dropped {EventType} {EventId}. No other service will learn of it.",
            typeof(TEvent).Name, integrationEvent.EventId);

        return Task.CompletedTask;
    }

    public Task PublishManyAsync(
        IEnumerable<IntegrationEvent> integrationEvents,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(integrationEvents);

        foreach (var integrationEvent in integrationEvents)
        {
            _logger.LogWarning(
                "Event bus is DISABLED. Dropped {EventType} {EventId}. No other service will learn of it.",
                integrationEvent.GetType().Name, integrationEvent.EventId);
        }

        return Task.CompletedTask;
    }
}
