using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MiniInvoice.Application.Common;

namespace MiniInvoice.Infrastructure.Persistence;

internal sealed class UnitOfWork(AppDbContext db) : IUnitOfWork
{
    // 2601: duplicate key in unique index; 2627: unique/primary key constraint violation.
    private static readonly int[] UniqueViolationErrors = [2601, 2627];

    // 547: foreign key or check constraint violation.
    private const int ConstraintViolationError = 547;

    public async Task ExecuteInTransactionAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken = default)
    {
        // Disposing without Commit rolls back, so an exception anywhere in work undoes everything.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await work(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConflictException("The record was changed by someone else. Reload it and try again.", ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sql && UniqueViolationErrors.Contains(sql.Number))
        {
            // The service checks uniqueness first; this covers two requests racing past that check.
            throw new ConflictException("The record conflicts with an existing one.", ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: ConstraintViolationError })
        {
            // E.g. deleting a customer while an invoice for it is being created.
            throw new ConflictException("The record is referenced by other records or breaks a data constraint.", ex);
        }
    }
}
