using MiniInvoice.Domain.Customers;
using MiniInvoice.Domain.Documents;

namespace MiniInvoice.Domain.Invoices;

/// <summary>Buyer details as printed on the document, copied from the customer when the draft is saved.</summary>
public sealed record CustomerSnapshot(Guid CustomerId, string Name, string TaxId, string BranchCode, string? Address)
{
    public static CustomerSnapshot From(Customer customer) =>
        new(customer.Id, customer.Name, customer.TaxId, customer.BranchCode, customer.Address);
}

/// <summary>
/// A sales invoice. While <see cref="InvoiceStatus.Draft"/> everything can be replaced;
/// totals are always recalculated from the lines, never accepted from the client.
/// </summary>
public class Invoice
{
    public const int MaxLines = 200;
    public const int NotesMaxLength = 1000;
    public const int VoidReasonMaxLength = 500;

    private readonly List<InvoiceLine> _lines = [];

    private Invoice() { } // EF Core

    public static Invoice CreateDraft(
        CustomerSnapshot customer,
        VatMode vatMode,
        decimal withholdingTaxRate,
        DateOnly? dueDate,
        string? notes,
        IReadOnlyList<InvoiceLineDraft> lines,
        DateTimeOffset now)
    {
        var invoice = new Invoice
        {
            Id = Guid.CreateVersion7(now),
            Status = InvoiceStatus.Draft,
            CreatedAt = now,
        };
        invoice.ApplyDraft(customer, vatMode, withholdingTaxRate, dueDate, notes, lines, now);
        return invoice;
    }

    public Guid Id { get; private set; }

    public InvoiceStatus Status { get; private set; }

    /// <summary>Assigned when the invoice is issued; null for drafts.</summary>
    public string? DocumentNumber { get; private set; }

    public Guid CustomerId { get; private set; }

    public string CustomerName { get; private set; } = string.Empty;

    public string CustomerTaxId { get; private set; } = string.Empty;

    public string CustomerBranchCode { get; private set; } = string.Empty;

    public string? CustomerAddress { get; private set; }

    public VatMode VatMode { get; private set; }

    /// <summary>VAT rate in percent, frozen on the document.</summary>
    public decimal VatRate { get; private set; }

    /// <summary>Withholding tax rate in percent; 0 = none.</summary>
    public decimal WithholdingTaxRate { get; private set; }

    public DateOnly? DueDate { get; private set; }

    public string? Notes { get; private set; }

    public decimal Subtotal { get; private set; }

    /// <summary>Amount VAT is charged on (pre-VAT value).</summary>
    public decimal VatableAmount { get; private set; }

    public decimal VatAmount { get; private set; }

    public decimal Total { get; private set; }

    public decimal WithholdingTaxAmount { get; private set; }

    /// <summary>What the customer actually pays: total − withholding tax.</summary>
    public decimal AmountDue { get; private set; }

    /// <summary>Sum of recorded payments.</summary>
    public decimal AmountPaid { get; private set; }

    /// <summary>Sum of credit notes issued against this invoice (VAT included).</summary>
    public decimal CreditedAmount { get; private set; }

    /// <summary>
    /// What is still owed: amount due − paid − credited. Negative means the customer paid more
    /// than the credited invoice is now worth (a refund is due). A void invoice owes nothing.
    /// </summary>
    /// <remarks>Withholding tax is not recalculated for credit notes.</remarks>
    public decimal Balance => Status == InvoiceStatus.Void ? 0m : AmountDue - AmountPaid - CreditedAmount;

    /// <summary>How much can still be credited: the total minus earlier credit notes.</summary>
    public decimal CreditableAmount => Total - CreditedAmount;

    public DateTimeOffset? VoidedAt { get; private set; }

    public string? VoidReason { get; private set; }

    /// <summary>Tax-invoice date: the Thai local date on which the invoice was issued.</summary>
    public DateOnly? IssueDate { get; private set; }

    public DateTimeOffset? IssuedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>SQL Server <c>rowversion</c>; concurrent edits fail instead of overwriting each other.</summary>
    public byte[]? RowVersion { get; private set; }

    public IReadOnlyList<InvoiceLine> Lines => _lines;

    public void UpdateDraft(
        CustomerSnapshot customer,
        VatMode vatMode,
        decimal withholdingTaxRate,
        DateOnly? dueDate,
        string? notes,
        IReadOnlyList<InvoiceLineDraft> lines,
        DateTimeOffset now)
    {
        EnsureDraft();
        ApplyDraft(customer, vatMode, withholdingTaxRate, dueDate, notes, lines, now);
    }

    /// <summary>The Thai local date the invoice would carry if it were issued at <paramref name="now"/>.</summary>
    public static DateOnly IssueDateFor(DateTimeOffset now) =>
        DateOnly.FromDateTime(DocumentNumbers.ToThaiTime(now).DateTime);

    /// <summary>
    /// Freezes the draft under <paramref name="documentNumber"/>. After this the invoice can no
    /// longer be edited or deleted.
    /// </summary>
    public void Issue(string documentNumber, DateTimeOffset now)
    {
        EnsureDraft();
        ArgumentException.ThrowIfNullOrWhiteSpace(documentNumber);

        var issueDate = IssueDateFor(now);
        if (DueDate < issueDate)
        {
            throw new InvalidOperationException("Due date cannot be before the issue date.");
        }

        Status = InvoiceStatus.Issued;
        DocumentNumber = documentNumber;
        IssueDate = issueDate;
        IssuedAt = now;
        UpdatedAt = now;
    }

    /// <summary>Adds a payment to an issued invoice; it becomes <see cref="InvoiceStatus.Paid"/> once nothing is owed.</summary>
    public void ApplyPayment(decimal amount, DateTimeOffset now)
    {
        if (Status != InvoiceStatus.Issued)
        {
            throw new InvalidOperationException($"Invoice is {Status}; payments can only be recorded on issued invoices.");
        }

        if (amount <= 0 || amount > Balance)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), amount, $"Amount must be between 0.01 and the balance {Balance}.");
        }

        AmountPaid += amount;
        if (Balance == 0)
        {
            Status = InvoiceStatus.Paid;
        }

        UpdatedAt = now;
    }

    /// <summary>
    /// Records a credit note against an issued (or paid) invoice. Once nothing is owed the
    /// invoice counts as settled (<see cref="InvoiceStatus.Paid"/>).
    /// </summary>
    public void ApplyCredit(decimal amount, DateTimeOffset now)
    {
        if (Status is not (InvoiceStatus.Issued or InvoiceStatus.Paid))
        {
            throw new InvalidOperationException($"Invoice is {Status}; credit notes need an issued invoice.");
        }

        if (amount <= 0 || amount > CreditableAmount)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), amount, $"Amount must be between 0.01 and {CreditableAmount}.");
        }

        CreditedAmount += amount;
        if (Balance <= 0)
        {
            Status = InvoiceStatus.Paid;
        }

        UpdatedAt = now;
    }

    /// <summary>
    /// Cancels an issued invoice that has no payments. The document number stays on the void
    /// invoice so the numbering has no gaps.
    /// </summary>
    public void Void(string reason, DateTimeOffset now)
    {
        if (Status != InvoiceStatus.Issued)
        {
            throw new InvalidOperationException($"Invoice is {Status}; only issued invoices can be voided.");
        }

        if (AmountPaid != 0 || CreditedAmount != 0)
        {
            throw new InvalidOperationException("Invoice has payments or credit notes and cannot be voided.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        Status = InvoiceStatus.Void;
        VoidReason = reason.Trim();
        VoidedAt = now;
        UpdatedAt = now;
    }

    public void EnsureDraft()
    {
        if (Status != InvoiceStatus.Draft)
        {
            throw new InvalidOperationException($"Invoice is {Status}; only drafts can be changed.");
        }
    }

    private void ApplyDraft(
        CustomerSnapshot customer,
        VatMode vatMode,
        decimal withholdingTaxRate,
        DateOnly? dueDate,
        string? notes,
        IReadOnlyList<InvoiceLineDraft> lines,
        DateTimeOffset now)
    {
        if (!Enum.IsDefined(vatMode))
        {
            throw new ArgumentOutOfRangeException(nameof(vatMode));
        }

        if (!InvoiceMath.WithholdingTaxRates.Contains(withholdingTaxRate))
        {
            throw new ArgumentOutOfRangeException(nameof(withholdingTaxRate), withholdingTaxRate, "Unsupported withholding tax rate.");
        }

        if (lines.Count is 0 or > MaxLines)
        {
            throw new ArgumentException($"An invoice needs 1 to {MaxLines} lines.", nameof(lines));
        }

        CustomerId = customer.CustomerId;
        CustomerName = customer.Name;
        CustomerTaxId = customer.TaxId;
        CustomerBranchCode = customer.BranchCode;
        CustomerAddress = customer.Address;
        VatMode = vatMode;
        VatRate = InvoiceMath.StandardVatRate;
        WithholdingTaxRate = withholdingTaxRate;
        DueDate = dueDate;
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();

        _lines.Clear();
        _lines.AddRange(lines.Select((line, i) => new InvoiceLine(Id, i + 1, line)));

        var totals = InvoiceMath.Totals(_lines.Select(l => l.Amount), VatMode, VatRate, WithholdingTaxRate);
        Subtotal = totals.Subtotal;
        VatableAmount = totals.VatableAmount;
        VatAmount = totals.VatAmount;
        Total = totals.Total;
        WithholdingTaxAmount = totals.WithholdingTaxAmount;
        AmountDue = totals.AmountDue;
        UpdatedAt = now;
    }
}
