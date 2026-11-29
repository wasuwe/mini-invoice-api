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
    Task ExecuteInTransactionAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken = default);
}
