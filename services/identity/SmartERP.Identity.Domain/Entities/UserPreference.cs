using SmartERP.Common.Entities;
using SmartERP.Identity.Domain.Enums;

namespace SmartERP.Identity.Domain.Entities;

/// <summary>
/// Per-user UI settings: theme, table page size, locale, and the dashboard card layout
/// behind the mockup's "Customize Dashboard" button.
/// </summary>
/// <remarks>
/// <para>
/// One row per user, created lazily on first write. Lives in Identity because it is keyed by user and
/// read on every page load alongside the profile - and because giving it its own service would mean a
/// second network hop to render a theme toggle.
/// </para>
/// <para>
/// <see cref="DashboardLayoutJson"/> is stored as opaque JSON rather than a table of card positions.
/// This is a considered exception to "no JSON blobs in a relational schema": nothing server-side ever
/// queries, aggregates, or joins on a card's position. It is a client-owned document that the server
/// stores and returns verbatim. Modelling it relationally would buy a migration every time a card is
/// added and answer no query anyone will ask.
/// </para>
/// </remarks>
public sealed class UserPreference : AuditableEntity
{
    /// <summary>
    /// Cap on the stored layout document. Without a bound, this column is an unauthenticated-ish
    /// storage primitive: any logged-in user can PUT a 50 MB string and do it once per second.
    /// </summary>
    public const int MaxDashboardLayoutLength = 8_000;

    /// <summary>EF Core materialisation constructor. Do not call.</summary>
    private UserPreference() { }

    private UserPreference(Guid userId)
    {
        UserId = userId;
        Theme = UiTheme.System;
        DefaultPageSize = 20;
        Locale = "en-IN";
    }

    public Guid UserId { get; private set; }

    public UiTheme Theme { get; private set; }

    /// <summary>
    /// Preferred rows per page. Constrained to the page sizes the UI offers; the server still
    /// enforces <c>PagedRequest.MaxPageSize</c> regardless of what is stored here.
    /// </summary>
    public int DefaultPageSize { get; private set; }

    /// <summary>
    /// BCP-47 tag. <c>en-IN</c> by default, which is what makes the currency pipe render
    /// <c>25,60,000</c> rather than <c>2,560,000</c>.
    /// </summary>
    public string Locale { get; private set; } = "en-IN";

    /// <summary>
    /// Client-owned JSON describing which dashboard cards are shown and in what order.
    /// Null until the user first customises. Never parsed server-side.
    /// </summary>
    public string? DashboardLayoutJson { get; private set; }

    public User User { get; private set; } = null!;

    /// <summary>Creates the defaults row for a user who has never set a preference.</summary>
    public static UserPreference CreateDefault(Guid userId)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("User id cannot be empty.", nameof(userId));
        }

        return new UserPreference(userId);
    }

    public void SetTheme(UiTheme theme) => Theme = theme;

    public void SetLocale(string locale)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(locale);
        Locale = locale.Trim();
    }

    public void SetDefaultPageSize(int pageSize)
    {
        if (pageSize is not (10 or 25 or 50 or 100))
        {
            throw new ArgumentOutOfRangeException(
                nameof(pageSize), pageSize, "Page size must be one of the sizes the UI offers: 10, 25, 50 or 100.");
        }

        DefaultPageSize = pageSize;
    }

    /// <summary>
    /// Stores the dashboard layout document. Pass null to reset to the default layout.
    /// </summary>
    /// <remarks>
    /// The length check lives here rather than only in a validator, because the invariant belongs to
    /// the entity: no code path, including a seeder or a future import job, should be able to write a
    /// row that violates the column's constraint and blow up in SQL instead of in C#.
    /// </remarks>
    public void SetDashboardLayout(string? layoutJson)
    {
        if (layoutJson is null)
        {
            DashboardLayoutJson = null;
            return;
        }

        if (layoutJson.Length > MaxDashboardLayoutLength)
        {
            throw new ArgumentException(
                $"Dashboard layout exceeds {MaxDashboardLayoutLength} characters.", nameof(layoutJson));
        }

        DashboardLayoutJson = layoutJson;
    }
}
