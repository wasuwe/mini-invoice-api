using MiniInvoice.Application.Common;

namespace MiniInvoice.Infrastructure.Audit;

/// <summary>Audit trail kept in process memory; used in demo mode instead of MongoDB.</summary>
internal sealed class InMemoryAuditLog : IAuditLog
{
    private readonly List<AuditEntry> _entries = [];
    private readonly Lock _gate = new();

    public Task WriteAsync(AuditEntry entry, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            _entries.Add(entry);
        }

        return Task.CompletedTask;
    }

    public Task<PagedResult<AuditEntry>> ListAsync(
        string entityType, string entityId, PageQuery query, CancellationToken cancellationToken = default)
    {
        List<AuditEntry> matches;
        lock (_gate)
        {
            // Stable sort keeps insertion order for entries with the same timestamp.
            matches = _entries.Where(e => e.EntityType == entityType && e.EntityId == entityId).OrderBy(e => e.At).ToList();
        }

        var page = matches.Skip(query.Skip).Take(query.PageSize).ToList();
        return Task.FromResult(new PagedResult<AuditEntry>(page, query.Page, query.PageSize, matches.Count));
    }
}
