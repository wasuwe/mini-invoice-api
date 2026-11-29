using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MiniInvoice.Application.Common;

namespace MiniInvoice.Infrastructure.Audit;

/// <summary>
/// An audit entry stored in SQL in the same transaction as the change it describes
/// (transactional outbox). <see cref="OutboxDispatcher"/> copies it to MongoDB afterwards.
/// </summary>
public sealed class AuditOutboxMessage
{
    public Guid Id { get; set; }

    public string EntityType { get; set; } = string.Empty;

    public string EntityId { get; set; } = string.Empty;

    public string Action { get; set; } = string.Empty;

    public DateTimeOffset At { get; set; }

    /// <summary>Who did it (display name), or "system".</summary>
    public string Actor { get; set; } = "system";

    /// <summary>Details as a JSON object of strings.</summary>
    public string Details { get; set; } = "{}";

    /// <summary>When it reached MongoDB; null = still pending.</summary>
    public DateTimeOffset? DispatchedAt { get; set; }

    public int Attempts { get; set; }

    public string? LastError { get; set; }

    public static AuditOutboxMessage From(AuditEntry entry) => new()
    {
        Id = Guid.CreateVersion7(entry.At),
        EntityType = entry.EntityType,
        EntityId = entry.EntityId,
        Action = entry.Action,
        At = entry.At,
        Actor = entry.Actor ?? "system",
        Details = JsonSerializer.Serialize(entry.Details),
    };

    public AuditEntry ToEntry() =>
        new(EntityType, EntityId, Action, At, JsonSerializer.Deserialize<Dictionary<string, string>>(Details) ?? [], Actor);
}

internal sealed class AuditOutboxMessageConfiguration : IEntityTypeConfiguration<AuditOutboxMessage>
{
    public void Configure(EntityTypeBuilder<AuditOutboxMessage> builder)
    {
        builder.ToTable("AuditOutbox");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.EntityType).HasMaxLength(50).IsUnicode(false).IsRequired();
        builder.Property(m => m.EntityId).HasMaxLength(64).IsUnicode(false).IsRequired();
        builder.Property(m => m.Action).HasMaxLength(50).IsUnicode(false).IsRequired();
        builder.Property(m => m.Actor).HasMaxLength(100).IsRequired();
        builder.Property(m => m.Details).IsRequired();
        builder.Property(m => m.LastError).HasMaxLength(1000);

        // The dispatcher scans pending messages in order; reads look up one entity's trail.
        builder.HasIndex(m => new { m.DispatchedAt, m.At });
        builder.HasIndex(m => new { m.EntityType, m.EntityId, m.At });
    }
}
