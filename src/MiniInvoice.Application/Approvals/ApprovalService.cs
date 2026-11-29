using System.Globalization;
using FluentValidation;
using FluentValidation.Results;
using MiniInvoice.Application.Common;
using MiniInvoice.Application.CreditNotes;
using MiniInvoice.Application.Invoices;
using MiniInvoice.Domain.Approvals;
using MiniInvoice.Domain.CreditNotes;
using MiniInvoice.Domain.Documents;
using MiniInvoice.Domain.Invoices;

namespace MiniInvoice.Application.Approvals;

public sealed record ApprovalCreateRequest(ApprovalKind Kind, Guid InvoiceId, decimal? Amount, string Reason);

public sealed record ApprovalDecision(string? Note);

public sealed record ApprovalResponse(
    Guid Id,
    ApprovalKind Kind,
    Guid InvoiceId,
    string InvoiceNumber,
    decimal? Amount,
    string Reason,
    ApprovalStatus Status,
    Guid? RequestedById,
    string RequestedByName,
    DateTimeOffset RequestedAt,
    string? DecidedByName,
    DateTimeOffset? DecidedAt,
    string? DecisionNote,
    string? ResultReference)
{
    public static ApprovalResponse From(ApprovalRequest r) => new(
        r.Id, r.Kind, r.InvoiceId, r.InvoiceNumber, r.Amount, r.Reason, r.Status, r.RequestedById, r.RequestedByName,
        r.RequestedAt, r.DecidedByName, r.DecidedAt, r.DecisionNote, r.ResultReference);
}

public interface IApprovalRepository
{
    Task<ApprovalRequest?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    Task<bool> AnyPendingAsync(Guid invoiceId, ApprovalKind kind, CancellationToken cancellationToken = default);

    /// <summary>Pending requests of one invoice, tracked for update.</summary>
    Task<IReadOnlyList<ApprovalRequest>> PendingForInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken = default);

    /// <summary>Newest first.</summary>
    Task<PagedResult<ApprovalRequest>> ListAsync(ApprovalStatus? status, Guid? invoiceId, PageQuery query, CancellationToken cancellationToken = default);

    void Add(ApprovalRequest request);
}

/// <summary>The action needs a second person's approval. Mapped to HTTP 409 with approvalRequired = true.</summary>
public sealed class ApprovalRequiredException(string message) : Exception(message);

/// <summary>The caller may not do this (e.g. approve their own request). Mapped to HTTP 403.</summary>
public sealed class ForbiddenException(string message) : Exception(message);

public sealed class ApprovalCreateValidator : AbstractValidator<ApprovalCreateRequest>
{
    public ApprovalCreateValidator()
    {
        RuleFor(r => r.Kind).IsInEnum();
        RuleFor(r => r.InvoiceId).NotEmpty();
        RuleFor(r => r.Reason).NotEmpty().MaximumLength(ApprovalRequest.ReasonMaxLength);
        When(r => r.Kind == ApprovalKind.CreditNote, () =>
            RuleFor(r => r.Amount).NotNull().GreaterThan(0).PrecisionScale(18, 2, ignoreTrailingZeros: true));
    }
}

/// <summary>
/// Maker-checker for voids and large credit notes: one person asks, a different Admin or
/// Accountant approves, and approval performs the action in the same transaction.
/// </summary>
public sealed class ApprovalService(
    IApprovalRepository approvals,
    IInvoiceRepository invoices,
    ICreditNoteRepository creditNotes,
    IDocumentNumberGenerator documentNumbers,
    IUnitOfWork unitOfWork,
    IAuditLog audit,
    ICurrentUser currentUser,
    IValidator<ApprovalCreateRequest> validator,
    IValidator<PageQuery> pageValidator,
    TimeProvider clock)
{
    public async Task<PagedResult<ApprovalResponse>> ListAsync(ApprovalStatus? status, Guid? invoiceId, PageQuery query, CancellationToken ct = default)
    {
        await pageValidator.EnsureValidAsync(query, ct);
        return (await approvals.ListAsync(status, invoiceId, query, ct)).Map(ApprovalResponse.From);
    }

    public async Task<ApprovalResponse> RequestAsync(ApprovalCreateRequest request, CancellationToken ct = default)
    {
        await validator.EnsureValidAsync(request, ct);
        var invoice = await invoices.FindAsync(request.InvoiceId, ct) ?? throw new NotFoundException("Invoice", request.InvoiceId);
        EnsureActionPossible(request.Kind, invoice, request.Amount);

        if (await approvals.AnyPendingAsync(invoice.Id, request.Kind, ct))
        {
            throw new ConflictException("A request of this kind is already waiting for approval for this invoice.");
        }

        var now = clock.GetUtcNow();
        var approval = new ApprovalRequest(request.Kind, invoice.Id, invoice.DocumentNumber!, request.Amount, request.Reason,
            currentUser.UserId, currentUser.Name, now);
        approvals.Add(approval);
        Audit(invoice.Id, "ApprovalRequested", now, approval);
        await unitOfWork.SaveChangesAsync(ct);
        return ApprovalResponse.From(approval);
    }

    public async Task<ApprovalResponse> ApproveAsync(Guid id, ApprovalDecision decision, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        ApprovalRequest approval = null!;

        await unitOfWork.ExecuteInTransactionAsync(async txCt =>
        {
            approval = await LoadPendingAsync(id, txCt);
            if (approval.IsRequestedBy(currentUser.UserId))
            {
                throw new ForbiddenException("The requester cannot approve their own request; another approver must decide.");
            }

            var invoice = await invoices.FindAsync(approval.InvoiceId, txCt) ?? throw new NotFoundException("Invoice", approval.InvoiceId);
            EnsureActionPossible(approval.Kind, invoice, approval.Amount);

            string? result = null;
            if (approval.Kind == ApprovalKind.VoidInvoice)
            {
                invoice.Void(approval.Reason, now);
                Audit(invoice.Id, "Voided", now, approval, ("reason", approval.Reason));

                // Nothing else can happen to a void invoice: close its other open requests.
                foreach (var other in (await approvals.PendingForInvoiceAsync(invoice.Id, txCt)).Where(o => o.Id != approval.Id))
                {
                    other.Reject(currentUser.UserId, currentUser.Name, "Invoice was voided.", now);
                    Audit(invoice.Id, "ApprovalRejected", now, other, ("note", "Invoice was voided."));
                }
            }
            else
            {
                var number = await documentNumbers.NextAsync(DocumentType.CreditNote, now, txCt);
                var note = new CreditNote(invoice, number, approval.Amount!.Value, approval.Reason, now);
                invoice.ApplyCredit(note.Amount, now);
                creditNotes.Add(note);
                result = note.DocumentNumber;
                Audit(invoice.Id, "CreditNoteIssued", now, approval, ("creditNoteNumber", note.DocumentNumber));
            }

            approval.Approve(currentUser.UserId, currentUser.Name, decision.Note, result, now);
            Audit(invoice.Id, "ApprovalApproved", now, approval);
            await unitOfWork.SaveChangesAsync(txCt);
        }, ct);

        return ApprovalResponse.From(approval);
    }

    /// <summary>Rejects (or, by the requester, withdraws) a pending request. A reason is required.</summary>
    public async Task<ApprovalResponse> RejectAsync(Guid id, ApprovalDecision decision, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(decision.Note))
        {
            throw new ValidationException([new ValidationFailure(nameof(ApprovalDecision.Note), "A reason is required to reject a request.")]);
        }

        var now = clock.GetUtcNow();
        var approval = await LoadPendingAsync(id, ct);
        approval.Reject(currentUser.UserId, currentUser.Name, decision.Note, now);
        Audit(approval.InvoiceId, "ApprovalRejected", now, approval, ("note", decision.Note));
        await unitOfWork.SaveChangesAsync(ct);
        return ApprovalResponse.From(approval);
    }

    private async Task<ApprovalRequest> LoadPendingAsync(Guid id, CancellationToken ct)
    {
        var approval = await approvals.FindAsync(id, ct) ?? throw new NotFoundException("Approval request", id);
        if (approval.Status != ApprovalStatus.Pending)
        {
            throw new ConflictException($"The request was already {approval.Status.ToString().ToLowerInvariant()}.");
        }

        return approval;
    }

    /// <summary>The invoice must still allow the action (it may have changed since the request).</summary>
    private static void EnsureActionPossible(ApprovalKind kind, Invoice invoice, decimal? amount)
    {
        if (kind == ApprovalKind.VoidInvoice)
        {
            if (invoice.Status != InvoiceStatus.Issued)
            {
                throw new ConflictException($"Invoice is {invoice.Status} and cannot be voided.");
            }

            if (invoice.AmountPaid != 0)
            {
                throw new ConflictException($"Invoice {invoice.DocumentNumber} has payments and cannot be voided.");
            }

            if (invoice.CreditedAmount != 0)
            {
                throw new ConflictException($"Invoice {invoice.DocumentNumber} has credit notes and cannot be voided.");
            }

            return;
        }

        if (invoice.Status is not (InvoiceStatus.Issued or InvoiceStatus.Paid))
        {
            throw new ConflictException($"Invoice is {invoice.Status}; credit notes need an issued invoice.");
        }

        if (amount > invoice.CreditableAmount)
        {
            throw new ValidationException([new ValidationFailure(nameof(ApprovalCreateRequest.Amount),
                $"Amount exceeds what can still be credited ({invoice.CreditableAmount.ToString("0.00", CultureInfo.InvariantCulture)}).")]);
        }
    }

    private void Audit(Guid invoiceId, string action, DateTimeOffset now, ApprovalRequest approval, params (string Key, string Value)[] extra)
    {
        var details = new Dictionary<string, string>
        {
            ["approvalId"] = approval.Id.ToString(),
            ["kind"] = approval.Kind.ToString(),
            ["requestedBy"] = approval.RequestedByName,
        };
        if (approval.Amount is { } a)
        {
            details["amount"] = a.ToString(CultureInfo.InvariantCulture);
        }

        foreach (var (key, value) in extra)
        {
            details[key] = value;
        }

        audit.Record(new AuditEntry("Invoice", invoiceId.ToString(), action, now, details));
    }
}
