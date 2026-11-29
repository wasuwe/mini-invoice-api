using MiniInvoice.Domain.Products;

namespace MiniInvoice.Application.Products;

/// <summary>Body for creating or replacing a product. <c>UnitPrice</c> is in baht, before VAT.</summary>
public sealed record ProductRequest(string Sku, string Name, string Unit, decimal UnitPrice);

public sealed record ProductResponse(
    Guid Id,
    string Sku,
    string Name,
    string Unit,
    decimal UnitPrice,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public static ProductResponse From(Product p) =>
        new(p.Id, p.Sku, p.Name, p.Unit, p.UnitPrice, p.IsActive, p.CreatedAt, p.UpdatedAt);
}
