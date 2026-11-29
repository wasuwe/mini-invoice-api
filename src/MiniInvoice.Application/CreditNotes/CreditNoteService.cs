using System.Globalization;
using FluentValidation;
using FluentValidation.Results;
using MiniInvoice.Application.Common;
using MiniInvoice.Application.Invoices;
using MiniInvoice.Domain.CreditNotes;
using MiniInvoice.Domain.Documents;
using MiniInvoice.Domain.Invoices;

namespace MiniInvoice.Application.CreditNotes;

public sealed record CreditNoteRequest(decimal Amount, string Reason);

public sealed record CreditNoteResponse(
    Guid Id,
    Guid InvoiceId,
    string DocumentNumber,
    DateOnly IssueDate,
    string Reason,
    decimal Amount,
    decimal NetAmount,
    decimal VatAmount,
    DateTimeOffset CreatedAt)
{
    public static CreditNoteResponse From(CreditNote c) =>
        new(c.Id, c.InvoiceId, c.DocumentNumber, c.IssueDate, c.Reason, c.Amount, c.NetAmount, c.VatAmount, c.CreatedAt);
}

public sealed class CreditNoteRequestValidator : AbstractValidator<CreditNoteRequest>
{
    public CreditNoteRequestValidator()
    {
        RuleFor(r => r.Amount).GreaterThan(0).PrecisionScale(18, 2, ignoreTrailingZeros: true);
        RuleFor(r => r.Reason).NotEmpty().MaximumLength(CreditNote.ReasonMaxLength);
    }
}

public interface ICreditNoteRepository
{
    Task<PagedResult<CreditNote>> ListForInvoiceAsync(Guid invoiceId, PageQuery query, CancellationToken cancellationToken = default);

    /// <summary>Credit notes issued on Thai local dates from <paramref name="from"/> to <paramref name="to"/>, inclusive.</summary>
    Task<IReadOnlyList<CreditNote>> ListIssuedBetweenAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CreditNote>> ListForInvoicesAsync(IReadOnlyCollection<Guid> invoiceIds, CancellationToken cancellationToken = default);

    void Add(CreditNote creditNote);
}

public sealed class CreditNoteService(
    ICreditNoteRepository creditNotes,
    IInvoiceRepository invoices,
    IDocumentNumberGenerator documentNumbers,
    IUnitOfWork unitOfWork,
    IAuditLog audit,
    IValidator<CreditNoteRequest> validator,
    IValidator<PageQuery> pageValidator,
    TimeProvider clock,
    Settings.ApprovalPolicy? approvalPolicy = null)
{
    public async Task<PagedResult<CreditNoteResponse>> ListAsync(Guid invoiceId, PageQuery query, CancellationToken ct = default)
    {
        await pageValidator.EnsureValidAsync(query, ct);
        _ = await invoices.FindAsync(invoiceId, ct) ?? throw new NotFoundException("Invoice", invoiceId);
        return (await creditNotes.ListForInvoiceAsync(invoiceId, query, ct)).Map(CreditNoteResponse.From);
    }

    /// <summary>
    /// Issues a credit note with the next CN number, in one transaction with the invoice update
    /// (retried as a whole on transient errors, like issuing and payments).
    /// </summary>
    public async Task<CreditNoteResponse> IssueAsync(Guid invoiceId, CreditNoteRequest request, CancellationToken ct = default)
    {
        await validator.EnsureValidAsync(request, ct);
        if (approvalPolicy?.CreditNoteNeedsApproval(request.Amount) == true)
        {
            throw new Approvals.ApprovalRequiredException(
                $"Credit notes above {approvalPolicy.CreditNoteLimit.ToString("#,##0.00", CultureInfo.InvariantCulture)} need a second person's approval: submit an approval request (POST /api/v1/approvals).");
        }

        var now = clock.GetUtcNow();
        CreditNote creditNote = null!;

        await unitOfWork.ExecuteInTransactionAsync(async txCt =>
        {
            var invoice = await invoices.FindAsync(invoiceId, txCt) ?? throw new NotFoundException("Invoice", invoiceId);
            if (invoice.Status is not (InvoiceStatus.Issued or InvoiceStatus.Paid))
            {
                throw new ConflictException($"Invoice is {invoice.Status}; credit notes need an issued invoice.");
            }

            if (request.Amount > invoice.CreditableAmount)
            {
                throw new ValidationException([new ValidationFailure(nameof(CreditNoteRequest.Amount),
                    $"Amount exceeds what can still be credited ({invoice.CreditableAmount.ToString("0.00", CultureInfo.InvariantCulture)}).")]);
            }

            var number = await documentNumbers.NextAsync(DocumentType.CreditNote, now, txCt);
            creditNote = new CreditNote(invoice, number, request.Amount, request.Reason, now);
            invoice.ApplyCredit(creditNote.Amount, now);
            creditNotes.Add(creditNote);
            audit.Record(new AuditEntry("Invoice", invoiceId.ToString(), "CreditNoteIssued", now, new Dictionary<string, string>
            {
                ["creditNoteNumber"] = creditNote.DocumentNumber,
                ["amount"] = creditNote.Amount.ToString(CultureInfo.InvariantCulture),
                ["reason"] = creditNote.Reason,
            }));

            await unitOfWork.SaveChangesAsync(txCt);
        }, ct);

        return CreditNoteResponse.From(creditNote);
    }
}
