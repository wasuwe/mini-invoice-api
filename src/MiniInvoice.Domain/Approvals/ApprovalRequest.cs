namespace MiniInvoice.Domain.Approvals;

public enum ApprovalKind
{
    VoidInvoice = 1,
    CreditNote = 2,
}

public enum ApprovalStatus
{
    Pending = 1,
    Approved = 2,
    Rejected = 3,
}

/// <summary>The requester tried to approve their own request (segregation of duties).</summary>
public sealed class SelfApprovalException() : InvalidOperationException("The requester cannot approve their own request.");

/// <summary>
/// A sensitive action waiting for a second person (maker-checker): voiding an invoice, or a credit
/// note above the limit. Approving carries out the action; the request records who asked, who
/// decided, when and why.
/// </summary>
public class ApprovalRequest
{
    public const int ReasonMaxLength = 500;

    private ApprovalRequest() { } // EF Core

    public ApprovalRequest(
        ApprovalKind kind,
        Guid invoiceId,
        string invoiceNumber,
        decimal? amount,
        string reason,
        Guid? requestedById,
        string requestedByName,
        DateTimeOffset now)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (kind == ApprovalKind.CreditNote && (amount is not > 0 || decimal.Round(amount.Value, 2) != amount))
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "A credit note request needs a positive amount with at most 2 decimals.");
        }

        Id = Guid.CreateVersion7(now);
        Kind = kind;
        InvoiceId = invoiceId;
        InvoiceNumber = invoiceNumber;
        Amount = kind == ApprovalKind.CreditNote ? amount : null;
        Reason = reason.Trim();
        Status = ApprovalStatus.Pending;
        RequestedById = requestedById;
        RequestedByName = requestedByName;
        RequestedAt = now;
    }

    public Guid Id { get; private set; }

    public ApprovalKind Kind { get; private set; }

    public Guid InvoiceId { get; private set; }

    public string InvoiceNumber { get; private set; } = string.Empty;

    /// <summary>Credit notes: the VAT-inclusive amount to credit.</summary>
    public decimal? Amount { get; private set; }

    public string Reason { get; private set; } = string.Empty;

    public ApprovalStatus Status { get; private set; }

    public Guid? RequestedById { get; private set; }

    public string RequestedByName { get; private set; } = string.Empty;

    public DateTimeOffset RequestedAt { get; private set; }

    public Guid? DecidedById { get; private set; }

    public string? DecidedByName { get; private set; }

    public DateTimeOffset? DecidedAt { get; private set; }

    public string? DecisionNote { get; private set; }

    /// <summary>What approving produced, e.g. the credit note number.</summary>
    public string? ResultReference { get; private set; }

    /// <summary>Concurrency token: two approvers deciding at once cannot both succeed.</summary>
    public byte[]? RowVersion { get; private set; }

    public bool IsRequestedBy(Guid? userId) => userId is not null && userId == RequestedById;

    public void Approve(Guid? deciderId, string deciderName, string? note, string? resultReference, DateTimeOffset now)
    {
        EnsurePending();
        if (IsRequestedBy(deciderId))
        {
            throw new SelfApprovalException();
        }

        Decide(ApprovalStatus.Approved, deciderId, deciderName, note, now);
        ResultReference = resultReference;
    }

    public void Reject(Guid? deciderId, string deciderName, string note, DateTimeOffset now)
    {
        EnsurePending();
        ArgumentException.ThrowIfNullOrWhiteSpace(note);
        Decide(ApprovalStatus.Rejected, deciderId, deciderName, note, now);
    }

    private void EnsurePending()
    {
        if (Status != ApprovalStatus.Pending)
        {
            throw new InvalidOperationException($"The request is already {Status}.");
        }
    }

    private void Decide(ApprovalStatus status, Guid? deciderId, string deciderName, string? note, DateTimeOffset now)
    {
        Status = status;
        DecidedById = deciderId;
        DecidedByName = deciderName;
        DecidedAt = now;
        DecisionNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }
}
