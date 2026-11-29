namespace MiniInvoice.Application.Common;

public interface IUnitOfWork
{
    /// <summary>
    /// Persists tracked changes. A unique-key violation is raised as <see cref="ConflictException"/>.
    /// </summary>
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
