namespace SmartERP.Common.Abstractions;

/// <summary>
/// The clock, injected rather than read from a static.
/// </summary>
/// <remarks>
/// <para>
/// Calling <c>DateTime.UtcNow</c> inside a service makes that service's time-dependent behaviour
/// untestable without <c>Thread.Sleep</c>. Leave balances accrue monthly, invoices go overdue after
/// 30 days, attendance decides late arrival against a shift start. All of that wants a clock you can
/// wind forward in a unit test.
/// </para>
/// <para>
/// <b>UTC everywhere.</b> Every timestamp SmartERP persists is UTC. Local time is a presentation
/// concern the Angular client applies. A server that stores IST and a report that assumes UTC is a
/// class of bug that surfaces once a year, at the worst possible moment, in the annual figures.
/// </para>
/// </remarks>
public interface IDateTimeProvider
{
    /// <summary>Now, in UTC.</summary>
    DateTime UtcNow { get; }

    /// <summary>Today's date in UTC, at midnight. For date-only comparisons like attendance.</summary>
    DateOnly TodayUtc { get; }

    /// <summary>Now, as an offset. Prefer this when the offset itself is meaningful.</summary>
    DateTimeOffset UtcNowOffset { get; }
}

/// <summary>
/// The real clock. Registered as a singleton; it holds no state.
/// </summary>
public sealed class SystemDateTimeProvider : IDateTimeProvider
{
    public DateTime UtcNow => DateTime.UtcNow;

    public DateOnly TodayUtc => DateOnly.FromDateTime(DateTime.UtcNow);

    public DateTimeOffset UtcNowOffset => DateTimeOffset.UtcNow;
}
