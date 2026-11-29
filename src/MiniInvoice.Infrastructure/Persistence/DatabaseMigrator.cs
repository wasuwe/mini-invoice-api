using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniInvoice.Infrastructure.Audit;
using MongoDB.Driver;

namespace MiniInvoice.Infrastructure.Persistence;

public static class DatabaseMigrator
{
    /// <summary>
    /// Applies pending EF Core migrations and creates the MongoDB audit index.
    /// Intended for local and container runs only.
    /// </summary>
    public static async Task MigrateDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (db.Database.IsSqlite())
        {
            // Demo mode: the migrations are written for SQL Server, so build the schema from the model.
            await db.Database.EnsureCreatedAsync(cancellationToken);
            return;
        }

        await db.Database.MigrateAsync(cancellationToken);
        await MongoAuditLog.EnsureIndexesAsync(scope.ServiceProvider.GetRequiredService<IMongoDatabase>(), cancellationToken);
    }
}
