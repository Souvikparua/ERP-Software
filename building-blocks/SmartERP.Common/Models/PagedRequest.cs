namespace SmartERP.Common.Models;

/// <summary>
/// Direction for <see cref="PagedRequest.SortBy"/>.
/// </summary>
public enum SortDirection
{
    Ascending = 0,
    Descending = 1
}

/// <summary>
/// The query-string contract shared by every list endpoint:
/// <c>GET /api/employees?pageNumber=2&amp;pageSize=25&amp;search=raj&amp;sortBy=joiningDate&amp;sortDirection=descending</c>
/// </summary>
/// <remarks>
/// Bound with <c>[FromQuery]</c>. Individual modules subclass this to add their own filters
/// (<c>EmployeeQueryParameters : PagedRequest</c> adds <c>DepartmentId</c> and <c>Status</c>).
/// </remarks>
public class PagedRequest
{
    /// <summary>
    /// Hard ceiling on page size. Without it, <c>?pageSize=1000000</c> is a free denial-of-service:
    /// the database happily materialises every invoice line in the company.
    /// </summary>
    public const int MaxPageSize = 100;

    public const int DefaultPageSize = 20;

    private int _pageNumber = 1;
    private int _pageSize = DefaultPageSize;

    /// <summary>One-based page index. Values below 1 are clamped to 1.</summary>
    public int PageNumber
    {
        get => _pageNumber;
        set => _pageNumber = value < 1 ? 1 : value;
    }

    /// <summary>Rows per page, clamped to <see cref="MaxPageSize"/>.</summary>
    public int PageSize
    {
        get => _pageSize;
        set => _pageSize = value switch
        {
            < 1 => DefaultPageSize,
            > MaxPageSize => MaxPageSize,
            _ => value
        };
    }

    /// <summary>
    /// Free-text search. What it matches is the module's business: for employees it is code,
    /// name, email and phone; for products it is name, SKU and barcode.
    /// </summary>
    public string? Search { get; set; }

    /// <summary>
    /// Property to sort by, in camelCase, matching the DTO. Services validate this against an
    /// allow-list - never interpolate it into SQL, and never pass it to
    /// <c>EF.Property&lt;object&gt;()</c> without checking it first.
    /// </summary>
    public string? SortBy { get; set; }

    public SortDirection SortDirection { get; set; } = SortDirection.Ascending;

    /// <summary>Rows to skip. Derived, not bound from the query string.</summary>
    public int Skip => (PageNumber - 1) * PageSize;

    /// <summary>Trimmed search term, or null when the caller sent blank/whitespace.</summary>
    public string? NormalisedSearch =>
        string.IsNullOrWhiteSpace(Search) ? null : Search.Trim();

    public bool IsDescending => SortDirection == SortDirection.Descending;
}
