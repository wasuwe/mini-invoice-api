using Microsoft.Extensions.Logging;
using MiniInvoice.Application.Common;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace MiniInvoice.Infrastructure.Audit;

/// <summary>Audit trail in the MongoDB collection <c>audit_log</c>.</summary>
internal sealed class MongoAuditLog(IMongoDatabase database, ILogger<MongoAuditLog> logger) : IAuditLog
{
    public const string CollectionName = "audit_log";

    private IMongoCollection<AuditDocument> Collection => database.GetCollection<AuditDocument>(CollectionName);

    public async Task WriteAsync(AuditEntry entry, CancellationToken cancellationToken = default)
    {
        try
        {
            await Collection.InsertOneAsync(AuditDocument.From(entry), cancellationToken: cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The SQL change is already committed; losing an audit entry must not turn it into an error.
            logger.LogError(ex, "Failed to write audit entry {Action} for {EntityType} {EntityId}",
                entry.Action, entry.EntityType, entry.EntityId);
        }
    }

    public async Task<PagedResult<AuditEntry>> ListAsync(
        string entityType, string entityId, PageQuery query, CancellationToken cancellationToken = default)
    {
        var filter = Builders<AuditDocument>.Filter.Where(d => d.EntityType == entityType && d.EntityId == entityId);

        var total = await Collection.CountDocumentsAsync(filter, cancellationToken: cancellationToken);
        var docs = await Collection.Find(filter)
            .SortBy(d => d.At).ThenBy(d => d.Id)
            .Skip(query.Skip).Limit(query.PageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<AuditEntry>(docs.Select(d => d.ToEntry()).ToList(), query.Page, query.PageSize, (int)total);
    }

    /// <summary>Creates the index used by <see cref="ListAsync"/>. Safe to call repeatedly.</summary>
    public static Task EnsureIndexesAsync(IMongoDatabase database, CancellationToken cancellationToken = default) =>
        database.GetCollection<AuditDocument>(CollectionName).Indexes.CreateOneAsync(
            new CreateIndexModel<AuditDocument>(
                Builders<AuditDocument>.IndexKeys.Ascending(d => d.EntityType).Ascending(d => d.EntityId).Ascending(d => d.At),
                new CreateIndexOptions { Name = "entity_at" }),
            cancellationToken: cancellationToken);

    // Ids are stored as strings and times as UTC dates so the documents read naturally in mongosh.
    internal sealed class AuditDocument
    {
        [BsonId]
        public ObjectId Id { get; set; }

        [BsonElement("entityType")]
        public string EntityType { get; set; } = string.Empty;

        [BsonElement("entityId")]
        public string EntityId { get; set; } = string.Empty;

        [BsonElement("action")]
        public string Action { get; set; } = string.Empty;

        [BsonElement("at")]
        [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
        public DateTime At { get; set; }

        [BsonElement("details")]
        public Dictionary<string, string> Details { get; set; } = [];

        public static AuditDocument From(AuditEntry e) => new()
        {
            Id = ObjectId.GenerateNewId(),
            EntityType = e.EntityType,
            EntityId = e.EntityId,
            Action = e.Action,
            At = e.At.UtcDateTime,
            Details = new Dictionary<string, string>(e.Details),
        };

        public AuditEntry ToEntry() =>
            new(EntityType, EntityId, Action, new DateTimeOffset(DateTime.SpecifyKind(At, DateTimeKind.Utc)), Details);
    }
}
