namespace MiniInvoice.Domain.Products;

/// <summary>A catalogue item. Its unit price is copied onto invoice lines when they are drafted.</summary>
public class Product
{
    public const int SkuMaxLength = 50;
    public const int NameMaxLength = 200;
    public const int UnitMaxLength = 30;

    private Product() { } // EF Core

    public Product(string sku, string name, string unit, decimal unitPrice, DateTimeOffset now)
    {
        Id = Guid.CreateVersion7(now);
        CreatedAt = now;
        Update(sku, name, unit, unitPrice, now);
    }

    public Guid Id { get; private set; }

    /// <summary>Stock-keeping unit; unique across the catalogue.</summary>
    public string Sku { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    /// <summary>Unit of measure shown on documents, e.g. "ชิ้น", "hour".</summary>
    public string Unit { get; private set; } = string.Empty;

    /// <summary>Price per unit before VAT, in baht.</summary>
    public decimal UnitPrice { get; private set; }

    /// <summary>Inactive products stay on past invoices but cannot be added to new lines.</summary>
    public bool IsActive { get; private set; } = true;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public void SetActive(bool isActive, DateTimeOffset now)
    {
        IsActive = isActive;
        UpdatedAt = now;
    }

    /// <summary>SKUs are compared and stored trimmed and upper-case, so "ab-1" and "AB-1" are the same product.</summary>
    public static string NormalizeSku(string sku) => sku.Trim().ToUpperInvariant();

    public void Update(string sku, string name, string unit, decimal unitPrice, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(sku))
        {
            throw new ArgumentException("SKU is required.", nameof(sku));
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Name is required.", nameof(name));
        }

        if (string.IsNullOrWhiteSpace(unit))
        {
            throw new ArgumentException("Unit is required.", nameof(unit));
        }

        if (unitPrice < 0 || decimal.Round(unitPrice, 2) != unitPrice)
        {
            throw new ArgumentOutOfRangeException(
                nameof(unitPrice), unitPrice, "Unit price must be zero or more with at most 2 decimal places.");
        }

        Sku = NormalizeSku(sku);
        Name = name.Trim();
        Unit = unit.Trim();
        UnitPrice = unitPrice;
        UpdatedAt = now;
    }
}
