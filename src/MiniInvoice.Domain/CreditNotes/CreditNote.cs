using MiniInvoice.Domain.Invoices;

namespace MiniInvoice.Domain.CreditNotes;

/// <summary>
/// ใบลดหนี้: reduces the value of an issued invoice (returned goods, a price correction, a
/// discount after the fact). The amount is VAT-inclusive; the VAT part is backed out at the
/// invoice's VAT rate. Immutable once issued.
/// </summary>
public class CreditNote
{
    public const int ReasonMaxLength = 500;

    private CreditNote() { } // EF Core

    public CreditNote(Invoice invoice, string documentNumber, decimal amount, string reason, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentNumber);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        if (amount <= 0 || decimal.Round(amount, 2) != amount)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), amount, "Amount must be positive with at most 2 decimal places.");
        }

        Id = Guid.CreateVersion7(now);
        InvoiceId = invoice.Id;
        DocumentNumber = documentNumber;
        IssueDate = Invoice.IssueDateFor(now);
        Reason = reason.Trim();
        Amount = amount;
        VatAmount = InvoiceMath.Round(amount * invoice.VatRate / (100m + invoice.VatRate));
        NetAmount = amount - VatAmount;
        CreatedAt = now;
    }

    public Guid Id { get; private set; }

    public Guid InvoiceId { get; private set; }

    /// <summary>e.g. <c>CN-202611-0001</c>.</summary>
    public string DocumentNumber { get; private set; } = string.Empty;

    /// <summary>Thai local date the credit note was issued.</summary>
    public DateOnly IssueDate { get; private set; }

    public string Reason { get; private set; } = string.Empty;

    /// <summary>Reduction of the invoice total, VAT included.</summary>
    public decimal Amount { get; private set; }

    /// <summary>VAT part of <see cref="Amount"/>; reported as negative output VAT.</summary>
    public decimal VatAmount { get; private set; }

    /// <summary><see cref="Amount"/> before VAT.</summary>
    public decimal NetAmount { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
}
