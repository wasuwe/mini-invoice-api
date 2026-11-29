namespace MiniInvoice.Domain.Invoices;

/// <summary>Input for one line. Description, unit and price are already resolved (e.g. copied from a product).</summary>
public sealed record InvoiceLineDraft(
    Guid? ProductId,
    string Description,
    string Unit,
    decimal Quantity,
    decimal UnitPrice,
    decimal Discount);

/// <summary>One line of an invoice. Values are copied, so later product edits do not change it.</summary>
public class InvoiceLine
{
    public const int DescriptionMaxLength = 500;
    public const int UnitMaxLength = 30;

    private InvoiceLine() { } // EF Core

    internal InvoiceLine(Guid invoiceId, int lineNumber, InvoiceLineDraft draft)
    {
        if (string.IsNullOrWhiteSpace(draft.Description))
        {
            throw new ArgumentException("Description is required.", nameof(draft));
        }

        if (string.IsNullOrWhiteSpace(draft.Unit))
        {
            throw new ArgumentException("Unit is required.", nameof(draft));
        }

        if (draft.Quantity <= 0 || decimal.Round(draft.Quantity, 4) != draft.Quantity)
        {
            throw new ArgumentOutOfRangeException(nameof(draft), "Quantity must be positive with at most 4 decimal places.");
        }

        if (!IsMoney(draft.UnitPrice) || !IsMoney(draft.Discount))
        {
            throw new ArgumentOutOfRangeException(nameof(draft), "Unit price and discount must be zero or more with at most 2 decimal places.");
        }

        var gross = InvoiceMath.LineGross(draft.Quantity, draft.UnitPrice);
        if (draft.Discount > gross)
        {
            throw new ArgumentOutOfRangeException(nameof(draft), "Discount cannot exceed quantity × unit price.");
        }

        Id = Guid.CreateVersion7();
        InvoiceId = invoiceId;
        LineNumber = lineNumber;
        ProductId = draft.ProductId;
        Description = draft.Description.Trim();
        Unit = draft.Unit.Trim();
        Quantity = draft.Quantity;
        UnitPrice = draft.UnitPrice;
        Discount = draft.Discount;
        Amount = gross - draft.Discount;
    }

    public Guid Id { get; private set; }

    public Guid InvoiceId { get; private set; }

    /// <summary>1-based position on the document.</summary>
    public int LineNumber { get; private set; }

    /// <summary>Catalogue product the line came from, if any.</summary>
    public Guid? ProductId { get; private set; }

    public string Description { get; private set; } = string.Empty;

    public string Unit { get; private set; } = string.Empty;

    public decimal Quantity { get; private set; }

    public decimal UnitPrice { get; private set; }

    /// <summary>Discount in baht for the whole line.</summary>
    public decimal Discount { get; private set; }

    /// <summary>round(quantity × unit price) − discount.</summary>
    public decimal Amount { get; private set; }

    private static bool IsMoney(decimal value) => value >= 0 && decimal.Round(value, 2) == value;
}
