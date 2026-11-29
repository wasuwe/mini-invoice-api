using MiniInvoice.Domain.Customers;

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
