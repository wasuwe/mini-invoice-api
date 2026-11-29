namespace MiniInvoice.Domain.Payments;

public enum PaymentMethod
{
    Cash = 1,
    BankTransfer = 2,
    Cheque = 3,
    CreditCard = 4,
}

/// <summary>
/// Money received against an issued invoice. Each payment gets its own receipt number.
/// Payments are immutable once recorded.
/// </summary>
public class Payment
{
    public const int ReferenceMaxLength = 100;

    private Payment() { } // EF Core

    public Payment(
        Guid invoiceId,
        string receiptNumber,
        decimal amount,
        DateOnly paidOn,
        PaymentMethod method,
        string? reference,
        DateTimeOffset now)
    {
        if (amount <= 0 || decimal.Round(amount, 2) != amount)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), amount, "Amount must be positive with at most 2 decimal places.");
        }

        if (!Enum.IsDefined(method))
        {
            throw new ArgumentOutOfRangeException(nameof(method));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(receiptNumber);

        Id = Guid.CreateVersion7(now);
        InvoiceId = invoiceId;
        ReceiptNumber = receiptNumber;
        Amount = amount;
        PaidOn = paidOn;
        Method = method;
        Reference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim();
        CreatedAt = now;
    }

    public Guid Id { get; private set; }

    public Guid InvoiceId { get; private set; }

    /// <summary>Receipt document number, e.g. <c>RC-202611-0001</c>.</summary>
    public string ReceiptNumber { get; private set; } = string.Empty;

    public decimal Amount { get; private set; }

    /// <summary>Date the money was received (Thai local date).</summary>
    public DateOnly PaidOn { get; private set; }

    public PaymentMethod Method { get; private set; }

    /// <summary>Bank transfer reference, cheque number, etc.</summary>
    public string? Reference { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
}
