namespace SmartERP.Common.Abstractions;

/// <summary>
/// Something that happened inside a single bounded context, expressed in that context's language
/// ("StockWentBelowReorderLevel"). Raised by an aggregate, handled in-process, inside the same
/// transaction as the change that caused it.
/// </summary>
/// <remarks>
/// Do not confuse this with an <c>IntegrationEvent</c> (see SmartERP.Contracts). A domain event is
/// private to the service and dies at the transaction boundary; an integration event is a public,
/// versioned fact broadcast over RabbitMQ for other services to consume. A domain event handler is
/// frequently the thing that decides to publish an integration event.
/// </remarks>
public interface IDomainEvent
{
    /// <summary>When the event occurred. Set at construction, never rewritten.</summary>
    DateTime OccurredAtUtc { get; }
}

/// <summary>
/// An aggregate root that accumulates domain events during a unit of work.
/// </summary>
/// <remarks>
/// The DbContext drains this collection inside <c>SaveChangesAsync</c>, after the rows are written
/// but before the transaction commits. Events raised while handling an event are picked up on the
/// next drain pass, so a handler may safely raise more.
/// </remarks>
public interface IHasDomainEvents
{
    IReadOnlyCollection<IDomainEvent> DomainEvents { get; }

    void RaiseDomainEvent(IDomainEvent domainEvent);

    void ClearDomainEvents();
}
