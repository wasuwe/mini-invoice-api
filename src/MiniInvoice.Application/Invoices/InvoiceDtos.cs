using FluentValidation;
using MiniInvoice.Application.Common;
using MiniInvoice.Domain.Common;
using MiniInvoice.Domain.Invoices;

namespace MiniInvoice.Application.Invoices;

/// <summary>Body for creating or replacing a draft invoice. Totals are always calculated by the server.</summary>
public sealed record InvoiceRequest(
    Guid CustomerId,
    VatMode VatMode,
    decimal WithholdingTaxRate,
    DateOnly? DueDate,
    string? Notes,
    IReadOnlyList<InvoiceLineRequest> Lines);

/// <summary>
/// One line. With <c>ProductId</c>, any of description, unit and unit price left empty is copied
/// from the product. Without it, all three are required.
/// </summary>
public sealed record InvoiceLineRequest(
    Guid? ProductId,
    string? Description,
    string? Unit,
    decimal Quantity,
    decimal? UnitPrice,
    decimal Discount = 0);

public sealed record InvoiceLineResponse(
    int LineNumber,
    Guid? ProductId,
    string Description,
    string Unit,
    decimal Quantity,
    decimal UnitPrice,
    decimal Discount,
    decimal Amount);

public sealed record InvoiceCustomerResponse(Guid Id, string Name, string TaxId, string BranchCode, string? Address);

public sealed record InvoiceResponse(
    Guid Id,
    InvoiceStatus Status,
    string? DocumentNumber,
    InvoiceCustomerResponse Customer,
    VatMode VatMode,
    decimal VatRate,
    decimal WithholdingTaxRate,
    DateOnly? DueDate,
    string? Notes,
    IReadOnlyList<InvoiceLineResponse> Lines,
    decimal Subtotal,
    decimal VatableAmount,
    decimal VatAmount,
    decimal Total,
    string TotalInWords,
    decimal WithholdingTaxAmount,
    decimal AmountDue,
    decimal AmountPaid,
    decimal CreditedAmount,
    decimal Balance,
    DateOnly? IssueDate,
    DateTimeOffset? IssuedAt,
    DateTimeOffset? VoidedAt,
    string? VoidReason,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public static InvoiceResponse From(Invoice i) => new(
        i.Id,
        i.Status,
        i.DocumentNumber,
        new InvoiceCustomerResponse(i.CustomerId, i.CustomerName, i.CustomerTaxId, i.CustomerBranchCode, i.CustomerAddress),
        i.VatMode,
        i.VatRate,
        i.WithholdingTaxRate,
        i.DueDate,
        i.Notes,
        i.Lines
            .OrderBy(l => l.LineNumber)
            .Select(l => new InvoiceLineResponse(
                l.LineNumber, l.ProductId, l.Description, l.Unit, l.Quantity, l.UnitPrice, l.Discount, l.Amount))
            .ToList(),
        i.Subtotal,
        i.VatableAmount,
        i.VatAmount,
        i.Total,
        ThaiBahtText.Convert(i.Total),
        i.WithholdingTaxAmount,
        i.AmountDue,
        i.AmountPaid,
        i.CreditedAmount,
        i.Balance,
        i.IssueDate,
        i.IssuedAt,
        i.VoidedAt,
        i.VoidReason,
        i.CreatedAt,
        i.UpdatedAt);
}

/// <summary>Row in the invoice list; lines are left out.</summary>
public sealed record InvoiceSummaryResponse(
    Guid Id,
    InvoiceStatus Status,
    string? DocumentNumber,
    Guid CustomerId,
    string CustomerName,
    decimal Total,
    decimal AmountDue,
    decimal Balance,
    DateOnly? IssueDate,
    DateOnly? DueDate,
    DateTimeOffset CreatedAt)
{
    public static InvoiceSummaryResponse From(Invoice i) =>
        new(i.Id, i.Status, i.DocumentNumber, i.CustomerId, i.CustomerName, i.Total, i.AmountDue, i.Balance, i.IssueDate, i.DueDate, i.CreatedAt);
}

public sealed record VoidInvoiceRequest(string Reason);

public sealed class VoidInvoiceRequestValidator : AbstractValidator<VoidInvoiceRequest>
{
    public VoidInvoiceRequestValidator()
    {
        RuleFor(r => r.Reason).NotEmpty().MaximumLength(Invoice.VoidReasonMaxLength);
    }
}

public sealed record AuditEntryResponse(string Action, DateTimeOffset At, string Actor, IReadOnlyDictionary<string, string> Details)
{
    public static AuditEntryResponse From(AuditEntry e) => new(e.Action, e.At, e.Actor ?? "system", e.Details);
}
