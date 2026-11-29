namespace MiniInvoice.Application.Common;

/// <summary>Paging and free-text search parameters shared by every list endpoint.</summary>
public sealed record PageQuery
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;
    public const int SearchMaxLength = 100;

    /// <summary>1-based page number.</summary>
    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = DefaultPageSize;

    /// <summary>Optional text matched against the resource's main fields.</summary>
    public string? Search { get; init; }

    public int Skip => (Page - 1) * PageSize;
}
