using FluentValidation;
using MiniInvoice.Domain.Invoices;

namespace MiniInvoice.Application.Invoices;

public sealed class InvoiceRequestValidator : AbstractValidator<InvoiceRequest>
{
    public InvoiceRequestValidator()
    {
        RuleFor(r => r.CustomerId).NotEmpty();
        RuleFor(r => r.VatMode).IsInEnum();

        RuleFor(r => r.WithholdingTaxRate)
            .Must(InvoiceMath.WithholdingTaxRates.Contains)
            .WithMessage($"'Withholding Tax Rate' must be one of: {string.Join(", ", InvoiceMath.WithholdingTaxRates.Order())} (percent).");

        RuleFor(r => r.Notes).MaximumLength(Invoice.NotesMaxLength);

        RuleFor(r => r.Lines)
            .NotEmpty()
            .Must(lines => lines is null || lines.Count <= Invoice.MaxLines)
            .WithMessage($"An invoice can have at most {Invoice.MaxLines} lines.");

        RuleForEach(r => r.Lines).SetValidator(new InvoiceLineRequestValidator());
    }
}

public sealed class InvoiceLineRequestValidator : AbstractValidator<InvoiceLineRequest>
{
    public InvoiceLineRequestValidator()
    {
        RuleFor(l => l.Quantity).GreaterThan(0).PrecisionScale(18, 4, ignoreTrailingZeros: true);
        RuleFor(l => l.Discount).GreaterThanOrEqualTo(0).PrecisionScale(18, 2, ignoreTrailingZeros: true);

        RuleFor(l => l.UnitPrice!.Value)
            .GreaterThanOrEqualTo(0)
            .PrecisionScale(18, 2, ignoreTrailingZeros: true)
            .OverridePropertyName(nameof(InvoiceLineRequest.UnitPrice))
            .When(l => l.UnitPrice is not null);

        RuleFor(l => l.Description).MaximumLength(InvoiceLine.DescriptionMaxLength);
        RuleFor(l => l.Unit).MaximumLength(InvoiceLine.UnitMaxLength);

        // A free-text line (no product) must say what it is, how it is counted and what it costs.
        When(l => l.ProductId is null, () =>
        {
            RuleFor(l => l.Description).NotEmpty().WithMessage("'Description' is required when no product is given.");
            RuleFor(l => l.Unit).NotEmpty().WithMessage("'Unit' is required when no product is given.");
            RuleFor(l => l.UnitPrice).NotNull().WithMessage("'Unit Price' is required when no product is given.");
        });
    }
}
