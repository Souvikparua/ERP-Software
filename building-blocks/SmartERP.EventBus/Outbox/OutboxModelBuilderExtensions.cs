using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace SmartERP.EventBus.Outbox;

/// <summary>
/// Adds MassTransit's inbox/outbox tables to a service's own DbContext.
/// </summary>
public static class OutboxModelBuilderExtensions
{
    /// <summary>
    /// Call from <c>OnModelCreating</c> in every service DbContext that publishes or consumes events.
    /// </summary>
    /// <remarks>
    /// <para>Creates three tables inside the service's <em>own</em> database:</para>
    /// <list type="bullet">
    ///   <item><description><c>OutboxMessage</c> - events staged by a transaction, awaiting delivery.</description></item>
    ///   <item><description><c>OutboxState</c> - per-transaction delivery bookkeeping.</description></item>
    ///   <item><description><c>InboxState</c> - consumed MessageIds, so a redelivered message is
    ///     recognised and skipped. This is what makes at-least-once delivery survivable.</description></item>
    /// </list>
    ///
    /// <para>They belong to the service, not to a shared "messaging" database. A shared outbox
    /// would be a distributed transaction between two databases, which is precisely the thing the
    /// outbox pattern exists to avoid needing.</para>
    ///
    /// <para>Because these tables live in the service's DbContext, they land in the service's EF
    /// migrations automatically. Forget this call and the model builds, the service starts, and the
    /// first publish fails with "Invalid object name 'OutboxMessage'".</para>
    /// </remarks>
    public static ModelBuilder AddOutboxAndInboxEntities(this ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.AddInboxStateEntity();
        modelBuilder.AddOutboxMessageEntity();
        modelBuilder.AddOutboxStateEntity();

        return modelBuilder;
    }
}
