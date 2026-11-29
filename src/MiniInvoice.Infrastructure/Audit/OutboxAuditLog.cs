using Microsoft.EntityFrameworkCore;
using MiniInvoice.Application.Common;
using MiniInvoice.Infrastructure.Persistence;

namespace MiniInvoice.Infrastructure.Audit;

/// <summary>
/// Writes audit entries to the SQL outbox (saved with the business change) and reads the trail.
/// With MongoDB, reads merge what has reached Mongo with what is still pending in the outbox, so
/// an entry is visible as soon as its transaction commits. In demo mode the outbox table is the
/// audit store.
/// </summary>
internal sealed class OutboxAuditLog(AppDbContext db, ICurrentUser currentUser, MongoAuditStore? mongo = null) : IAuditLog
{
    private DateTimeOffset _lastAt = DateTimeOffset.MinValue;

    /// <summary>Stages the entry, stamped with the signed-in user unless it names an actor itself.</summary>
    /// <remarks>
    /// Entries recorded in one request often share a timestamp; each is nudged 1 ms after the
    /// previous so the trail keeps the order they happened in. 1 ms survives every store
    /// (MongoDB keeps milliseconds).
    /// </remarks>
    public void Record(AuditEntry entry)
    {
        var at = entry.At <= _lastAt ? _lastAt.AddMilliseconds(1) : entry.At;
        _lastAt = at;
        db.AuditOutbox.Add(AuditOutboxMessage.From(entry with { At = at, Actor = entry.Actor ?? currentUser.Name }));
    }

    public async Task<PagedResult<AuditEntry>> ListAsync(
        string entityType, string entityId, PageQuery query, CancellationToken cancellationToken = default)
    {
        var outbox = db.AuditOutbox.AsNoTracking().Where(m => m.EntityType == entityType && m.EntityId == entityId);

        List<(Guid? Id, AuditEntry Entry)> all;
        if (mongo is null)
        {
            all = (await outbox.ToListAsync(cancellationToken)).Select(m => ((Guid?)m.Id, m.ToEntry())).ToList();
        }
        else
        {
            var pending = await outbox.Where(m => m.DispatchedAt == null).ToListAsync(cancellationToken);
            var stored = await mongo.ListAsync(entityType, entityId, cancellationToken);

            // A message can be in Mongo and still look pending if the dispatcher crashed between
            // the insert and marking it dispatched; the message id removes that duplicate.
            var storedIds = stored.Where(s => s.MessageId is not null).Select(s => s.MessageId!.Value).ToHashSet();
            all = stored.Select(s => (s.MessageId, s.Entry))
                .Concat(pending.Where(p => !storedIds.Contains(p.Id)).Select(p => ((Guid?)p.Id, p.ToEntry())))
                .ToList();
        }

        // An entity's trail is short (tens of entries), so it is ordered and paged in memory.
        var ordered = all.OrderBy(x => x.Entry.At).ThenBy(x => x.Id).Select(x => x.Entry).ToList();
        return new PagedResult<AuditEntry>(
            ordered.Skip(query.Skip).Take(query.PageSize).ToList(), query.Page, query.PageSize, ordered.Count);
    }
}
