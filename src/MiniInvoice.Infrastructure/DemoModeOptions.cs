namespace MiniInvoice.Infrastructure;

/// <summary>
/// Self-contained demo: SQLite in the container instead of SQL Server, and an in-memory audit
/// log instead of MongoDB. The schema and sample data are created on every start, so data lives
/// only as long as the instance (on Vercel, until it scales to zero).
/// </summary>
public sealed class DemoModeOptions
{
    public const string SectionName = "DemoMode";

    public bool Enabled { get; set; }

    /// <summary>SQLite file. Defaults to the temp directory, which is writable in the container.</summary>
    public string? DatabasePath { get; set; }

    public string ResolveDatabasePath() =>
        string.IsNullOrWhiteSpace(DatabasePath)
            ? Path.Combine(Path.GetTempPath(), "mini-invoice-demo.db")
            : DatabasePath;
}
