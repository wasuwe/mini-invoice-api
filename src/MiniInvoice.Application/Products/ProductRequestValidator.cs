using FluentValidation;
using MiniInvoice.Domain.Products;

namespace MiniInvoice.Application.Products;

public sealed class ProductRequestValidator : AbstractValidator<ProductRequest>
{
    /// <summary>Largest value that fits <c>decimal(18,2)</c>.</summary>
    public const decimal MaxUnitPrice = 9_999_999_999_999_999.99m;

    public ProductRequestValidator()
    {
        RuleFor(r => r.Sku)
            .NotEmpty()
            .MaximumLength(Product.SkuMaxLength)
            .Matches("^[A-Za-z0-9][A-Za-z0-9._-]*$")
            .WithMessage("'Sku' may contain only letters, digits, dot, underscore and hyphen, and must start with a letter or digit.");

        RuleFor(r => r.Name).NotEmpty().MaximumLength(Product.NameMaxLength);
        RuleFor(r => r.Unit).NotEmpty().MaximumLength(Product.UnitMaxLength);

        RuleFor(r => r.UnitPrice)
            .InclusiveBetween(0m, MaxUnitPrice)
            .PrecisionScale(18, 2, ignoreTrailingZeros: true);
    }
}
