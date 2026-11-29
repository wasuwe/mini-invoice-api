using FluentValidation;
using MiniInvoice.Application.Common;
using MiniInvoice.Application.Invoices;
using MiniInvoice.Domain.Products;

namespace MiniInvoice.Application.Products;

public sealed class ProductService(
    IProductRepository products,
    IInvoiceRepository invoices,
    IUnitOfWork unitOfWork,
    IValidator<ProductRequest> validator,
    IValidator<PageQuery> pageValidator,
    TimeProvider clock)
{
    private const string Resource = "Product";

    public async Task<PagedResult<ProductResponse>> ListAsync(PageQuery query, CancellationToken ct = default)
    {
        await pageValidator.EnsureValidAsync(query, ct);
        var page = await products.ListAsync(query, ct);
        return page.Map(ProductResponse.From);
    }

    public async Task<ProductResponse> GetAsync(Guid id, CancellationToken ct = default) =>
        ProductResponse.From(await FindOrThrowAsync(id, ct));

    public async Task<ProductResponse> CreateAsync(ProductRequest request, CancellationToken ct = default)
    {
        await validator.EnsureValidAsync(request, ct);
        await EnsureUniqueAsync(Product.NormalizeSku(request.Sku), excludeId: null, ct);

        var product = new Product(request.Sku, request.Name, request.Unit, request.UnitPrice, clock.GetUtcNow());

        products.Add(product);
        await unitOfWork.SaveChangesAsync(ct);
        return ProductResponse.From(product);
    }

    public async Task<ProductResponse> UpdateAsync(Guid id, ProductRequest request, CancellationToken ct = default)
    {
        await validator.EnsureValidAsync(request, ct);
        var product = await FindOrThrowAsync(id, ct);
        await EnsureUniqueAsync(Product.NormalizeSku(request.Sku), excludeId: id, ct);

        product.Update(request.Sku, request.Name, request.Unit, request.UnitPrice, clock.GetUtcNow());

        await unitOfWork.SaveChangesAsync(ct);
        return ProductResponse.From(product);
    }

    /// <summary>
    /// Deletes a product that no invoice uses yet. Once invoices reference it, deleting is
    /// refused with a conflict and the product should be deactivated instead.
    /// </summary>
    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var product = await FindOrThrowAsync(id, ct);
        if (await invoices.AnyForProductAsync(id, ct))
        {
            throw new ConflictException(
                $"Product {id} is used by invoices and cannot be deleted. Deactivate it instead.");
        }

        products.Remove(product);
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>Turns the product on or off for new invoices. Existing invoices are unaffected.</summary>
    public async Task<ProductResponse> SetActiveAsync(Guid id, bool isActive, CancellationToken ct = default)
    {
        var product = await FindOrThrowAsync(id, ct);
        product.SetActive(isActive, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
        return ProductResponse.From(product);
    }

    private async Task<Product> FindOrThrowAsync(Guid id, CancellationToken ct) =>
        await products.FindAsync(id, ct) ?? throw new NotFoundException(Resource, id);

    private async Task EnsureUniqueAsync(string sku, Guid? excludeId, CancellationToken ct)
    {
        if (await products.SkuExistsAsync(sku, excludeId, ct))
        {
            throw new ConflictException($"A product with SKU {sku} already exists.");
        }
    }
}
