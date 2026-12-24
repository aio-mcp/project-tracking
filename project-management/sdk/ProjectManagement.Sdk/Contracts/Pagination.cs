namespace ProjectManagement.Sdk.Contracts;

/// <summary>A single validation problem associated with a request field.</summary>
public sealed record ValidationError(string Field, string Message);

/// <summary>Pagination request parameters shared by list/query/search contracts.</summary>
public record PageRequest
{
    public const int DefaultPageSize = 50;
    public const int MaxPageSize = 200;

    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = DefaultPageSize;
}

/// <summary>A page of results plus totals for pagination-aware callers.</summary>
public sealed record PagedResult<T>
{
    public required IReadOnlyList<T> Items { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = PageRequest.DefaultPageSize;
    public int TotalCount { get; init; }
    public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
    public bool HasNextPage => Page < TotalPages;
    public bool HasPreviousPage => Page > 1 && TotalPages > 0;

    public static PagedResult<T> Empty(int page = 1, int pageSize = PageRequest.DefaultPageSize) => new()
    {
        Items = [],
        Page = page,
        PageSize = pageSize,
        TotalCount = 0
    };

    public static PagedResult<T> From(IReadOnlyList<T> allItems, int page, int pageSize)
    {
        if (page < 1)
        {
            throw new Exceptions.ValidationException(nameof(page), "Page must be greater than or equal to 1.");
        }

        if (pageSize < 1 || pageSize > PageRequest.MaxPageSize)
        {
            throw new Exceptions.ValidationException(nameof(pageSize), $"PageSize must be between 1 and {PageRequest.MaxPageSize}.");
        }

        var skip = (page - 1) * pageSize;
        var items = skip >= allItems.Count
            ? (IReadOnlyList<T>)[]
            : allItems.Skip(skip).Take(pageSize).ToList();

        return new PagedResult<T>
        {
            Items = items,
            Page = page,
            PageSize = pageSize,
            TotalCount = allItems.Count
        };
    }

    public static PagedResult<T> From(IReadOnlyList<T> allItems, PageRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return From(allItems, request.Page, request.PageSize);
    }

    public PagedResult<TOut> Map<TOut>(Func<T, TOut> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        return new PagedResult<TOut>
        {
            Items = Items.Select(selector).ToList(),
            Page = Page,
            PageSize = PageSize,
            TotalCount = TotalCount
        };
    }
}
