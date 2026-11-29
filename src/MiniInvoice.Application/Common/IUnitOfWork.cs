namespace MiniInvoice.Application.Common;

public interface IUnitOfWork
{
    /// <summary>
    /// Persists tracked changes. A unique-key violation or a concurrent edit is raised as <see cref="ConflictException"/>.
    /// </summary>
    Task SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs <paramref name="work"/> in one database transaction. It commits only if
    /// <paramref name="work"/> completes; any exception rolls everything back.
    /// </summary>
    /// <remarks>
    /// On a transient database error (e.g. Azure SQL resuming from auto-pause) the whole
    /// transaction is retried. Each attempt starts with an empty change tracker, so
    /// <paramref name="work"/> must load everything it changes itself and must be safe to run again.
    /// </remarks>
    Task ExecuteInTransactionAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken = default);
}
