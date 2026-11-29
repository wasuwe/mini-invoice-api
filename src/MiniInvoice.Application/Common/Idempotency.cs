using System.Security.Cryptography;
using System.Text;

namespace MiniInvoice.Application.Common;

/// <summary>
/// Remembers which resource an <c>Idempotency-Key</c> created, together with a hash of the
/// request, so a retried request returns the original result instead of doing the work again.
/// Saved in the same transaction as the resource it points to.
/// </summary>
public sealed class IdempotencyRecord
{
    public const int KeyMaxLength = 100;

    private IdempotencyRecord() { } // EF Core

    public IdempotencyRecord(string key, string requestHash, Guid resourceId, DateTimeOffset createdAt)
    {
        Key = key;
        RequestHash = requestHash;
        ResourceId = resourceId;
        CreatedAt = createdAt;
    }

    public string Key { get; private set; } = string.Empty;

    /// <summary>SHA-256 (hex) of the operation name and request values.</summary>
    public string RequestHash { get; private set; } = string.Empty;

    public Guid ResourceId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Hashes the parts with an unambiguous separator; values must be culture-invariant strings.</summary>
    public static string Hash(params string?[] parts)
    {
        var canonical = string.Join('\u001f', parts.Select(p => p ?? "␀"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    /// <summary>1–100 printable ASCII characters, e.g. a UUID the client generates per attempt.</summary>
    public static bool IsValidKey(string? key) =>
        !string.IsNullOrEmpty(key) && key.Length <= KeyMaxLength && key.All(c => c is >= '!' and <= '~');
}

public interface IIdempotencyStore
{
    Task<IdempotencyRecord?> FindAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Tracked and saved with the next <see cref="IUnitOfWork.SaveChangesAsync"/>.</summary>
    void Add(IdempotencyRecord record);
}

/// <summary>The key was already used for a different request. Mapped to HTTP 422.</summary>
public sealed class IdempotencyKeyReusedException(string key)
    : Exception($"Idempotency-Key '{key}' was already used with a different request.");
