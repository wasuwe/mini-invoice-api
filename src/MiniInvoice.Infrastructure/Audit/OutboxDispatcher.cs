using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MiniInvoice.Infrastructure.Persistence;

namespace MiniInvoice.Infrastructure.Audit;

/// <summary>
/// Copies pending audit messages from the SQL outbox to MongoDB, oldest first, and marks them
/// dispatched. If MongoDB is down, messages stay pending and are retried with backoff; nothing
/// is lost, and reads still show them (see <see cref="OutboxAuditLog"/>).
/// </summary>
internal sealed class OutboxDispatcher(IServiceScopeFactory scopes, TimeProvider clock, ILogger<OutboxDispatcher> logger)
    : BackgroundService
{
    private const int BatchSize = 100;
    private static readonly TimeSpan IdleDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var failures = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            TimeSpan delay;
            try
            {
                var sent = await DispatchBatchAsync(stoppingToken);
                failures = 0;
                delay = sent == BatchSize ? TimeSpan.Zero : IdleDelay; // keep going while there is a backlog
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                failures++;
                delay = TimeSpan.FromSeconds(Math.Min(MaxBackoff.TotalSeconds, Math.Pow(2, failures)));
                logger.LogWarning(ex, "Audit outbox dispatch failed (attempt {Failures}); retrying in {Delay}", failures, delay);
            }

            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, clock, stoppingToken).ContinueWith(_ => { }, TaskScheduler.Default);
            }
        }
    }

    /// <returns>How many messages were dispatched.</returns>
    internal async Task<int> DispatchBatchAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var mongo = scope.ServiceProvider.GetRequiredService<MongoAuditStore>();

        var batch = await db.AuditOutbox
            .Where(m => m.DispatchedAt == null)
            .OrderBy(m => m.At).ThenBy(m => m.Id)
            .Take(BatchSize)
            .ToListAsync(ct);

        if (batch.Count == 0)
        {
            return 0;
        }

        try
        {
            await mongo.InsertAsync(batch, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            foreach (var message in batch)
            {
                message.Attempts++;
                message.LastError = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message;
            }

            await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }

        var now = clock.GetUtcNow();
        foreach (var message in batch)
        {
            message.DispatchedAt = now;
            message.Attempts++;
            message.LastError = null;
        }

        // If this save fails the batch is sent again next time; the unique messageId makes that harmless.
        await db.SaveChangesAsync(ct);
        return batch.Count;
    }
}
