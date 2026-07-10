using MassTransit;
using Microsoft.Extensions.Logging;
using SmartERP.Common.Abstractions;
using SmartERP.Common.Constants;
using SmartERP.Contracts;

namespace SmartERP.EventBus.Publishing;

/// <summary>
/// The real <see cref="IEventPublisher"/>. Stages events on the transactional outbox via MassTransit.
/// </summary>
/// <remarks>
/// Scoped, deliberately. It shares a scope - and therefore a DbContext and a transaction - with the
/// service method that called it. That is what makes <c>SaveChangesAsync</c> commit the domain rows
/// and the outbox rows together.
/// </remarks>
internal sealed class MassTransitEventPublisher : IEventPublisher
{
    private readonly IPublishEndpoint _publishEndpoint;
    private readonly ICurrentUser _currentUser;
    private readonly ILogger<MassTransitEventPublisher> _logger;

    public MassTransitEventPublisher(
        IPublishEndpoint publishEndpoint,
        ICurrentUser currentUser,
        ILogger<MassTransitEventPublisher> logger)
    {
        _publishEndpoint = publishEndpoint;
        _currentUser = currentUser;
        _logger = logger;
    }

    public async Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken = default)
        where TEvent : IntegrationEvent
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        Stamp(integrationEvent);

        // MassTransit dispatches on the *runtime* type when the argument is typed as object,
        // and on the compile-time type otherwise. Publishing a TEvent constrained to
        // IntegrationEvent is fine here because TEvent is the concrete event type at the call
        // site - but see PublishManyAsync, where it very much is not.
        await _publishEndpoint.Publish(integrationEvent, context =>
        {
            context.Headers.Set(ErpHeaders.CorrelationId, integrationEvent.CorrelationId);
            context.MessageId = integrationEvent.EventId;
        }, cancellationToken);

        _logger.LogDebug(
            "Staged {EventType} {EventId} on the outbox (correlation {CorrelationId})",
            typeof(TEvent).Name, integrationEvent.EventId, integrationEvent.CorrelationId ?? "-");
    }

    public async Task PublishManyAsync(
        IEnumerable<IntegrationEvent> integrationEvents,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(integrationEvents);

        foreach (var integrationEvent in integrationEvents)
        {
            Stamp(integrationEvent);

            // GetType(), not the static IntegrationEvent type. Publishing a variable declared as
            // the base type would route every event to the `IntegrationEvent` exchange, where no
            // consumer is bound, and the message would vanish without error. This overload takes
            // the runtime Type explicitly and is the only correct way to publish a heterogeneous
            // collection.
            await _publishEndpoint.Publish(integrationEvent, integrationEvent.GetType(), context =>
            {
                context.Headers.Set(ErpHeaders.CorrelationId, integrationEvent.CorrelationId);
                context.MessageId = integrationEvent.EventId;
            }, cancellationToken);

            _logger.LogDebug(
                "Staged {EventType} {EventId} on the outbox (correlation {CorrelationId})",
                integrationEvent.GetType().Name, integrationEvent.EventId, integrationEvent.CorrelationId ?? "-");
        }
    }

    /// <summary>
    /// Attaches the ambient correlation id, unless the caller set one explicitly.
    /// </summary>
    private void Stamp(IntegrationEvent integrationEvent) =>
        integrationEvent.CorrelationId ??= _currentUser.CorrelationId;
}
