using MiniInvoice.Application.Common;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace MiniInvoice.Infrastructure.Audit;

/// <summary>
/// Shape of the MongoDB audit collection <c>audit_log</c>: its document type and indexes.
/// Reads and writes go through <see cref="MongoAuditStore"/>.
/// </summary>
internal static class MongoAuditLog
{
    public const string CollectionName = "audit_log";

    public static IMongoCollection<AuditDocument> Collection(IMongoDatabase database) =>
        database.GetCollection<AuditDocument>(CollectionName);

    /// <summary>Indexes for reads and for idempotent inserts. Safe to call repeatedly.</summary>
    public static Task EnsureIndexesAsync(IMongoDatabase database, CancellationToken cancellationToken = default) =>
        Collection(database).Indexes.CreateManyAsync(
        [
            new CreateIndexModel<AuditDocument>(
                Builders<AuditDocument>.IndexKeys.Ascending(d => d.EntityType).Ascending(d => d.EntityId).Ascending(d => d.At),
                new CreateIndexOptions { Name = "entity_at" }),

            // Sparse: entries written before the outbox existed have no messageId.
            new CreateIndexModel<AuditDocument>(
                Builders<AuditDocument>.IndexKeys.Ascending(d => d.MessageId),
                new CreateIndexOptions { Name = "message_id", Unique = true, Sparse = true }),
        ], cancellationToken);

    // Ids are stored as strings and times as UTC dates so the documents read naturally in mongosh.
    internal sealed class AuditDocument
    {
        [BsonId]
        public ObjectId Id { get; set; }

        /// <summary>Id of the outbox message this came from; makes re-sending harmless.</summary>
        [BsonElement("messageId")]
        [BsonIgnoreIfNull]
        public string? MessageId { get; set; }

        [BsonElement("entityType")]
        public string EntityType { get; set; } = string.Empty;

        [BsonElement("entityId")]
        public string EntityId { get; set; } = string.Empty;

        [BsonElement("action")]
        public string Action { get; set; } = string.Empty;

        [BsonElement("at")]
        [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
        public DateTime At { get; set; }

        [BsonElement("actor")]
        [BsonIgnoreIfNull]
        public string? Actor { get; set; }

        [BsonElement("details")]
        public Dictionary<string, string> Details { get; set; } = [];

        public static AuditDocument From(AuditOutboxMessage m)
        {
            var entry = m.ToEntry();
            return new AuditDocument
            {
                Id = ObjectId.GenerateNewId(),
                MessageId = m.Id.ToString(),
                EntityType = entry.EntityType,
                EntityId = entry.EntityId,
                Action = entry.Action,
                At = entry.At.UtcDateTime,
                Actor = entry.Actor,
                Details = new Dictionary<string, string>(entry.Details),
            };
        }

        public AuditEntry ToEntry() =>
            new(EntityType, EntityId, Action, new DateTimeOffset(DateTime.SpecifyKind(At, DateTimeKind.Utc)), Details, Actor);
    }
}
