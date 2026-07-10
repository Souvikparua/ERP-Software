namespace SmartERP.Common.Models;

/// <summary>
/// One page of rows plus the metadata a table component needs to render a paginator.
/// </summary>
/// <typeparam name="T">The DTO in the page. Never a domain entity.</typeparam>
public sealed class PagedResult<T>
{
    public PagedResult(IReadOnlyList<T> items, int totalCount, int pageNumber, int pageSize)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentOutOfRangeException.ThrowIfNegative(totalCount);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageNumber, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

        Items = items;
        TotalCount = totalCount;
        PageNumber = pageNumber;
        PageSize = pageSize;
    }

    public IReadOnlyList<T> Items { get; }

    /// <summary>Rows matching the filter across all pages, not just this one.</summary>
    public int TotalCount { get; }

    public int PageNumber { get; }

    public int PageSize { get; }

    /// <summary>
    /// Ceiling division. Zero rows means zero pages, not one empty page - Angular Material's
    /// paginator renders "0 of 0" correctly from that, and "1 of 0" incorrectly from the alternative.
    /// </summary>
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);

    public bool HasPreviousPage => PageNumber > 1;

    public bool HasNextPage => PageNumber < TotalPages;

    /// <summary>An empty page, for when a filter matches nothing.</summary>
    public static PagedResult<T> Empty(int pageNumber = 1, int pageSize = PagedRequest.DefaultPageSize) =>
        new([], 0, pageNumber, pageSize);
}
