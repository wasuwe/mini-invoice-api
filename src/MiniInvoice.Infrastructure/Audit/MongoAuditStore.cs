using MiniInvoice.Application.Common;
using MongoDB.Driver;
using static MiniInvoice.Infrastructure.Audit.MongoAuditLog;

namespace MiniInvoice.Infrastructure.Audit;

/// <summary>Reads and writes the MongoDB audit trail, which the outbox dispatcher feeds.</summary>
internal sealed class MongoAuditStore(IMongoDatabase database)
{
    private const int DuplicateKey = 11000;

    /// <summary>
    /// Inserts outbox messages. Safe to repeat: <c>messageId</c> is unique, so a message that is
    /// already there (a retry after a crash) is skipped instead of duplicated.
    /// </summary>
    public async Task InsertAsync(IReadOnlyCollection<AuditOutboxMessage> messages, CancellationToken cancellationToken)
    {
        if (messages.Count == 0)
        {
            return;
        }

        try
        {
            await Collection(database).InsertManyAsync(
                messages.Select(AuditDocument.From),
                new InsertManyOptions { IsOrdered = false },
                cancellationToken);
        }
        catch (MongoBulkWriteException<AuditDocument> ex) when (ex.WriteErrors.All(e => e.Code == DuplicateKey) && ex.WriteConcernError is null)
        {
            // Every failure was "already inserted"; the rest went in.
        }
    }

    public async Task<IReadOnlyList<(Guid? MessageId, AuditEntry Entry)>> ListAsync(
        string entityType, string entityId, CancellationToken cancellationToken)
    {
        var docs = await Collection(database)
            .Find(d => d.EntityType == entityType && d.EntityId == entityId)
            .SortBy(d => d.At)
            .ToListAsync(cancellationToken);

        return docs.Select(d => (d.MessageId is null ? (Guid?)null : Guid.Parse(d.MessageId), d.ToEntry())).ToList();
    }
}
