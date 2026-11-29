using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniInvoice.Application.Common;
using MiniInvoice.Domain.Documents;

namespace MiniInvoice.Infrastructure.Persistence;

/// <summary>
/// Running numbers from the <c>DocumentSequence</c> table, advanced with a single
/// <c>MERGE ... OUTPUT</c> statement.
/// </summary>
/// <remarks>
/// <para><c>HOLDLOCK</c> (serializable) makes the upsert safe for the first document of a month:
/// two transactions cannot both see "no row" and insert it. For an existing row, the update lock
/// makes concurrent issuers queue until the current transaction commits or rolls back.</para>
/// <para>Because the lock is held until the end of the caller's transaction, a rolled-back issue
/// gives its number back and the next issuer gets the same number: no gaps, no duplicates.</para>
/// </remarks>
internal sealed class DocumentNumberGenerator(AppDbContext db) : IDocumentNumberGenerator
{
    private const string NextNumberSql = """
        MERGE [DocumentSequence] WITH (HOLDLOCK) AS target
        USING (SELECT @documentType AS DocumentType, @period AS Period) AS source
            ON target.DocumentType = source.DocumentType AND target.Period = source.Period
        WHEN MATCHED THEN
            UPDATE SET LastNumber = target.LastNumber + 1
        WHEN NOT MATCHED THEN
            INSERT (DocumentType, Period, LastNumber) VALUES (source.DocumentType, source.Period, 1)
        OUTPUT inserted.LastNumber AS [Value];
        """;

    // Demo mode. SQLite allows one writer at a time and EF starts transactions with BEGIN
    // IMMEDIATE, so this upsert is serialized just like the SQL Server version.
    private const string NextNumberSqlite = """
        INSERT INTO "DocumentSequence" ("DocumentType", "Period", "LastNumber") VALUES (@documentType, @period, 1)
        ON CONFLICT ("DocumentType", "Period") DO UPDATE SET "LastNumber" = "LastNumber" + 1
        RETURNING "LastNumber" AS "Value";
        """;

    public async Task<string> NextAsync(DocumentType type, DateTimeOffset issuedAt, CancellationToken cancellationToken = default)
    {
        if (db.Database.CurrentTransaction is null)
        {
            // Without a surrounding transaction the number would be committed even if issuing failed,
            // leaving a gap in the sequence.
            throw new InvalidOperationException("Document numbers must be taken inside a transaction.");
        }

        var period = DocumentNumbers.PeriodOf(issuedAt);

        // Parameter types match the columns (tinyint, char(6)) so the primary-key seek is used
        // and only this one row/range is locked.
        var numbers = db.Database.IsSqlite()
            ? await db.Database
                .SqlQueryRaw<int>(
                    NextNumberSqlite,
                    new SqliteParameter("@documentType", (byte)type),
                    new SqliteParameter("@period", period))
                .ToListAsync(cancellationToken)
            : await db.Database
                .SqlQueryRaw<int>(
                    NextNumberSql,
                    new SqlParameter("@documentType", SqlDbType.TinyInt) { Value = (byte)type },
                    new SqlParameter("@period", SqlDbType.Char, 6) { Value = period })
                .ToListAsync(cancellationToken);

        return DocumentNumbers.Format(type, period, numbers.Single());
    }
}
