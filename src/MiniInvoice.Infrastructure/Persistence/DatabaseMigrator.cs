using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniInvoice.Infrastructure.Audit;
using MongoDB.Driver;
using Npgsql;

namespace MiniInvoice.Infrastructure.Persistence;

public static class DatabaseMigrator
{
    // Arbitrary, fixed key for pg_advisory_lock: "prepare the demo database".
    private const long PrepareLockKey = 0x4D494E49_4E56; // "MINI" "NV"

    /// <summary>Applies the schema (see <see cref="PrepareDatabaseAsync"/>) without seeding.</summary>
    public static Task MigrateDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken = default) =>
        services.PrepareDatabaseAsync(migrate: true, seed: null, cancellationToken);

    /// <summary>
    /// Brings the database up to date and optionally loads data:
    /// SQL Server applies EF migrations and the MongoDB audit indexes; SQLite and Postgres (demo
    /// modes, whose migrations are not maintained) build the schema from the model.
    /// On Postgres, where several instances may start at once against the same database, schema
    /// creation and <paramref name="seed"/> run under an advisory lock, so exactly one instance
    /// does the work and the others then find it done.
    /// </summary>
    public static async Task PrepareDatabaseAsync(
        this IServiceProvider services,
        bool migrate,
        Func<IServiceProvider, CancellationToken, Task>? seed,
        CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        if (db.Database.IsNpgsql())
        {
            var settings = scope.ServiceProvider.GetRequiredService<PostgresSettings>();

            // A dedicated direct connection: a session-level lock would be lost behind a pooler.
            await using var lockConnection = new NpgsqlConnection(settings.InitConnectionString);
            await lockConnection.OpenAsync(cancellationToken);
            await ExecuteAsync(lockConnection, $"SELECT pg_advisory_lock({PrepareLockKey})", cancellationToken);
            try
            {
                if (migrate)
                {
                    await db.Database.EnsureCreatedAsync(cancellationToken);
                }

                if (seed is not null)
                {
                    await seed(services, cancellationToken);
                }
            }
            finally
            {
                await ExecuteAsync(lockConnection, $"SELECT pg_advisory_unlock({PrepareLockKey})", CancellationToken.None);
            }

            return;
        }

        if (migrate)
        {
            if (db.Database.IsSqlite())
            {
                await db.Database.EnsureCreatedAsync(cancellationToken);
            }
            else
            {
                await db.Database.MigrateAsync(cancellationToken);
                await MongoAuditLog.EnsureIndexesAsync(scope.ServiceProvider.GetRequiredService<IMongoDatabase>(), cancellationToken);
            }
        }

        if (seed is not null)
        {
            await seed(services, cancellationToken);
        }
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
