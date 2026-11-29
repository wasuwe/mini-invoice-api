using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Npgsql;
using Microsoft.EntityFrameworkCore;
using MiniInvoice.Application.Common;

namespace MiniInvoice.Infrastructure.Persistence;

internal sealed class UnitOfWork(AppDbContext db) : IUnitOfWork
{
    // 2601: duplicate key in unique index; 2627: unique/primary key constraint violation.
    private static readonly int[] UniqueViolationErrors = [2601, 2627];

    // 547: foreign key or check constraint violation.
    private const int ConstraintViolationError = 547;

    // SQLite (demo mode): SQLITE_CONSTRAINT and its UNIQUE / PRIMARYKEY extended codes.
    private const int SqliteConstraint = 19;
    private const int SqliteUnique = 2067;
    private const int SqlitePrimaryKey = 1555;

    public Task ExecuteInTransactionAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken = default)
    {
        // With EnableRetryOnFailure, EF refuses user transactions unless they run inside the
        // execution strategy, which then replays the whole block on a transient error.
        var strategy = db.Database.CreateExecutionStrategy();

        return strategy.ExecuteAsync(async ct =>
        {
            // Forget entities from earlier reads or a failed attempt; work reloads what it needs.
            db.ChangeTracker.Clear();

            // Disposing without Commit rolls back, so an exception anywhere in work undoes everything.
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await work(ct);
            await transaction.CommitAsync(ct);
        }, cancellationToken);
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
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ConflictException("The record conflicts with an existing one.", ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation or PostgresErrorCodes.CheckViolation })
        {
            throw new ConflictException("The record is referenced by other records or breaks a data constraint.", ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqliteException { SqliteExtendedErrorCode: SqliteUnique or SqlitePrimaryKey })
        {
            throw new ConflictException("The record conflicts with an existing one.", ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqliteException { SqliteErrorCode: SqliteConstraint })
        {
            throw new ConflictException("The record is referenced by other records or breaks a data constraint.", ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: ConstraintViolationError })
        {
            // E.g. deleting a customer while an invoice for it is being created.
            throw new ConflictException("The record is referenced by other records or breaks a data constraint.", ex);
        }
    }
}
