namespace MiniInvoice.Application.Common;

/// <summary>One thing that happened to a document, e.g. "Issued" or "PaymentRecorded".</summary>
public sealed record AuditEntry(
    string EntityType,
    string EntityId,
    string Action,
    DateTimeOffset At,
    IReadOnlyDictionary<string, string> Details,
    string? Actor = null);

/// <summary>
/// Append-only trail of document events.
/// </summary>
public interface IAuditLog
{
    /// <summary>
    /// Stages an entry that is saved by the next <see cref="IUnitOfWork.SaveChangesAsync"/>, in the
    /// same transaction as the change it describes (transactional outbox): if the change rolls
    /// back, so does the entry, and once it commits the entry cannot be lost. Call it before
    /// saving, and inside the work of <see cref="IUnitOfWork.ExecuteInTransactionAsync"/>.
    /// </summary>
    void Record(AuditEntry entry);

    /// <summary>Entries for one entity, oldest first.</summary>
    Task<PagedResult<AuditEntry>> ListAsync(string entityType, string entityId, PageQuery query, CancellationToken cancellationToken = default);
}
