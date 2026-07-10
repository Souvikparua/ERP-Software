namespace SmartERP.Contracts;

/// <summary>
/// Base for every fact one service broadcasts to the others.
/// </summary>
/// <remarks>
/// <para>
/// An integration event is a <em>public, versioned statement about the past</em>. It is not a command
/// ("ReserveStock") and not a question ("IsStockAvailable"). Name them in the past tense, and let the
/// consumer decide what it means to them: <c>InvoiceRaised</c> means "update the receivable" to Finance
/// and "refresh the dashboard" to Reporting, and neither concern belongs to Sales.
/// </para>
///
/// <para><b>The append-only rule.</b> Once an event ships, its properties are frozen. Adding a nullable
/// property is safe. Removing one, renaming one, or narrowing a type breaks every consumer still running
/// the previous build - and during a rolling deploy that is <em>guaranteed</em> to be some of them. To
/// change shape, publish <c>InvoiceRaisedV2</c> alongside, migrate consumers, then retire the original.</para>
///
/// <para><b>Deliberately no MassTransit dependency.</b> These are plain records. The transport is an
/// implementation detail of SmartERP.EventBus; a contract that imports <c>MassTransit</c> is a contract
/// that cannot be referenced by a consumer which does not use MassTransit.</para>
///
/// <para><b>Carry the data, not a pointer to it.</b> An event that says "invoice 7f3a changed, go ask
/// Sales" reintroduces the synchronous coupling the bus exists to remove, and races with the sender.
/// Include the fields consumers need, denormalised. Yes, that means <c>CustomerName</c> travels with the
/// event and may be stale by the time it lands - which is exactly right: an invoice records the customer's
/// name <em>as it was when invoiced</em>.</para>
/// </remarks>
public abstract record IntegrationEvent
{
    protected IntegrationEvent()
    {
        EventId = Guid.NewGuid();
        OccurredAtUtc = DateTime.UtcNow;
    }

    /// <summary>
    /// Unique per publication. Consumers store it to make handling idempotent - the bus guarantees
    /// at-least-once delivery, so a consumer <em>will</em> eventually see the same event twice.
    /// </summary>
    /// <remarks>
    /// A plain random <see cref="Guid.NewGuid"/>, not a sequential one: this key is written to a
    /// consumer-side inbox table on a different database with a different index layout, and random
    /// distribution is a feature there. Ordering is the bus's job, not this id's. (Contracts also
    /// deliberately takes no dependency on SmartERP.Common, so it could not reach SequentialGuid
    /// even if we wanted it.)
    /// </remarks>
    public Guid EventId { get; init; }

    /// <summary>
    /// When the fact became true in the publishing service, not when it was delivered.
    /// Consumers must never assume delivery order matches this - RabbitMQ does not promise it
    /// across queues, and a retried message can arrive after a later one.
    /// </summary>
    public DateTime OccurredAtUtc { get; init; }

    /// <summary>
    /// Flows from the originating HTTP request through every downstream call and message,
    /// so one user action is greppable across eight processes. Null for events raised by
    /// background jobs, which have no request to correlate to.
    /// </summary>
    /// <remarks>
    /// Settable, unlike the other two properties, because the publisher stamps it at the boundary
    /// rather than making every call site remember to. A generic <c>PublishAsync&lt;TEvent&gt;</c>
    /// cannot use a <c>with</c> expression to rewrite an <c>init</c> property on an unconstrained
    /// <c>TEvent</c>, so the alternative is forcing the correlation id into every event constructor.
    /// </remarks>
    public string? CorrelationId { get; set; }
}
