namespace MiniInvoice.Application.Common;

/// <summary>One thing that happened to a document, e.g. "Issued" or "PaymentRecorded".</summary>
public sealed record AuditEntry(
    string EntityType,
    string EntityId,
    string Action,
    DateTimeOffset At,
    IReadOnlyDictionary<string, string> Details);

/// <summary>
/// Append-only trail of document events (stored in MongoDB).
/// </summary>
public interface IAuditLog
{
    /// <summary>
    /// Best effort: called after the SQL transaction commits, and never throws. If the audit store
    /// is down the business operation still succeeds and the failure is logged.
    /// </summary>
    Task WriteAsync(AuditEntry entry, CancellationToken cancellationToken = default);

    /// <summary>Entries for one entity, oldest first.</summary>
    Task<PagedResult<AuditEntry>> ListAsync(string entityType, string entityId, PageQuery query, CancellationToken cancellationToken = default);
}
