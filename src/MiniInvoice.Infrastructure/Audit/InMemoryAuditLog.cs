using MiniInvoice.Application.Common;

namespace MiniInvoice.Infrastructure.Audit;

/// <summary>
/// Audit trail kept in process memory, not tied to any transaction.
/// No longer registered: demo mode now uses the SQL outbox table (<see cref="OutboxAuditLog"/>)
/// so audit entries commit and roll back with the change they describe.
/// </summary>
[Obsolete("Superseded by OutboxAuditLog; kept until removal is approved.")]
internal sealed class InMemoryAuditLog : IAuditLog
{
    private readonly List<AuditEntry> _entries = [];
    private readonly Lock _gate = new();

    public void Record(AuditEntry entry)
    {
        lock (_gate)
        {
            _entries.Add(entry);
        }
    }

    public Task<PagedResult<AuditEntry>> ListAsync(
        string entityType, string entityId, PageQuery query, CancellationToken cancellationToken = default)
    {
        List<AuditEntry> matches;
        lock (_gate)
        {
            matches = _entries.Where(e => e.EntityType == entityType && e.EntityId == entityId).OrderBy(e => e.At).ToList();
        }

        var page = matches.Skip(query.Skip).Take(query.PageSize).ToList();
        return Task.FromResult(new PagedResult<AuditEntry>(page, query.Page, query.PageSize, matches.Count));
    }
}
