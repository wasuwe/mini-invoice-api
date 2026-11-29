using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MiniInvoice.Application.Common;

namespace MiniInvoice.Infrastructure.Persistence;

internal sealed class UnitOfWork(AppDbContext db) : IUnitOfWork
{
    // 2601: duplicate key in unique index; 2627: unique/primary key constraint violation.
    private static readonly int[] UniqueViolationErrors = [2601, 2627];

    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sql && UniqueViolationErrors.Contains(sql.Number))
        {
            // The service checks uniqueness first; this covers two requests racing past that check.
            throw new ConflictException("The record conflicts with an existing one.", ex);
        }
    }
}
