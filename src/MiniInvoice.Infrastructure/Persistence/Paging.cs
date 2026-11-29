using Microsoft.EntityFrameworkCore;
using MiniInvoice.Application.Common;

namespace MiniInvoice.Infrastructure.Persistence;

internal static class Paging
{
    /// <summary>Runs a count and a page query. <paramref name="source"/> must already be ordered.</summary>
    public static async Task<PagedResult<T>> ToPagedResultAsync<T>(
        this IOrderedQueryable<T> source, PageQuery query, CancellationToken cancellationToken)
    {
        var total = await source.CountAsync(cancellationToken);
        var items = total == 0
            ? []
            : await source.Skip(query.Skip).Take(query.PageSize).ToListAsync(cancellationToken);

        return new PagedResult<T>(items, query.Page, query.PageSize, total);
    }
}
