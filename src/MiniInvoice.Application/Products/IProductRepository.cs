using MiniInvoice.Application.Common;
using MiniInvoice.Domain.Products;

namespace MiniInvoice.Application.Products;

public interface IProductRepository
{
    Task<Product?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Product>> FindManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default);

    /// <summary>True when another product (not <paramref name="excludeId"/>) already uses <paramref name="sku"/>.</summary>
    Task<bool> SkuExistsAsync(string sku, Guid? excludeId, CancellationToken cancellationToken = default);

    /// <summary>Lists products ordered by SKU; <see cref="PageQuery.Search"/> matches SKU or name.</summary>
    Task<PagedResult<Product>> ListAsync(PageQuery query, CancellationToken cancellationToken = default);

    void Add(Product product);

    void Remove(Product product);
}
