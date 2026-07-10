using SmartERP.Contracts;

namespace SmartERP.EventBus;

/// <summary>
/// Publishes integration events. The only thing an Application layer ever sees of the message bus.
/// </summary>
/// <remarks>
/// <para>
/// Application code depends on this interface, never on <c>IPublishEndpoint</c>. That keeps
/// MassTransit out of the use-case layer, and - more usefully - lets a unit test assert
/// "raising an invoice publishes InvoiceRaised" against a fake, with no broker in sight.
/// </para>
///
/// <para><b>Publishing is transactional.</b> When the service is wired with the EF Core outbox
/// (it is), <see cref="PublishAsync{TEvent}"/> does not hit RabbitMQ. It writes a row to the
/// <c>OutboxMessage</c> table in the <em>same DbContext, same transaction</em> as the domain change
/// that caused it. A background delivery service drains that table afterwards.</para>
///
/// <para>This is the whole point. Without an outbox, a service that saves an invoice and then
/// publishes <c>InvoiceRaised</c> has two failure modes it cannot recover from: the process dies
/// after the commit and before the publish (Finance never learns of the invoice), or the publish
/// succeeds and the transaction rolls back (Finance books a receivable for an invoice that does
/// not exist). Both are silent. Both are found in production, months later, during a reconciliation.</para>
///
/// <para>The cost is that delivery is <b>at-least-once</b>, never exactly-once. Consumers must be
/// idempotent - deduplicate on <see cref="IntegrationEvent.EventId"/>.</para>
/// </remarks>
public interface IEventPublisher
{
    /// <summary>
    /// Enqueues an event for publication as part of the current unit of work.
    /// </summary>
    /// <remarks>
    /// Returns as soon as the outbox row is staged. The event is NOT on the wire when this
    /// completes, and is not on the wire until <c>SaveChangesAsync</c> commits. If the
    /// surrounding transaction rolls back, the event is never sent.
    /// </remarks>
    Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken = default)
        where TEvent : IntegrationEvent;

    /// <summary>
    /// Enqueues several events in one go. Same transactional semantics as
    /// <see cref="PublishAsync{TEvent}"/>; all of them commit, or none do.
    /// </summary>
    Task PublishManyAsync(IEnumerable<IntegrationEvent> integrationEvents, CancellationToken cancellationToken = default);
}
