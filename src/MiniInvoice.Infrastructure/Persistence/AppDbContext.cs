using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using MiniInvoice.Application.Common;
using MiniInvoice.Infrastructure.Audit;
using MiniInvoice.Domain.Approvals;
using MiniInvoice.Domain.CreditNotes;
using MiniInvoice.Domain.Customers;
using MiniInvoice.Domain.Documents;
using MiniInvoice.Domain.Invoices;
using MiniInvoice.Domain.Payments;
using MiniInvoice.Domain.Products;
using MiniInvoice.Domain.Settings;
using MiniInvoice.Domain.Users;

namespace MiniInvoice.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<Product> Products => Set<Product>();

    public DbSet<Invoice> Invoices => Set<Invoice>();

    public DbSet<Payment> Payments => Set<Payment>();

    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    public DbSet<CreditNote> CreditNotes => Set<CreditNote>();

    public DbSet<AuditOutboxMessage> AuditOutbox => Set<AuditOutboxMessage>();

    public DbSet<AppUser> Users => Set<AppUser>();

    public DbSet<CompanyProfile> CompanyProfiles => Set<CompanyProfile>();

    public DbSet<ApprovalRequest> ApprovalRequests => Set<ApprovalRequest>();

    public DbSet<DocumentSequence> DocumentSequences => Set<DocumentSequence>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        if (Database.IsNpgsql())
        {
            AdjustForPostgres(modelBuilder);
        }
    }

    /// <summary>
    /// The configurations are written for SQL Server. Postgres has no <c>rowversion</c> and does not
    /// accept [bracket] identifiers in raw SQL, so those parts are restated here.
    /// </summary>
    private static void AdjustForPostgres(ModelBuilder modelBuilder)
    {
        var invoice = modelBuilder.Entity<Invoice>();
        invoice.Ignore(i => i.RowVersion);
        // xmin is Postgres' built-in row version: a concurrent edit still fails instead of overwriting.
        invoice.Property<uint>("xmin").IsRowVersion();
        invoice.HasIndex(i => i.DocumentNumber).IsUnique().HasFilter("\"DocumentNumber\" IS NOT NULL");

        var approval = modelBuilder.Entity<ApprovalRequest>();
        approval.Ignore(a => a.RowVersion);
        approval.Property<uint>("xmin").IsRowVersion();

        modelBuilder.Entity<Product>().ToTable(t => t.HasCheckConstraint("CK_Product_UnitPrice_NonNegative", "\"UnitPrice\" >= 0"));
        modelBuilder.Entity<Payment>().ToTable(t => t.HasCheckConstraint("CK_Payment_Amount_Positive", "\"Amount\" > 0"));
        modelBuilder.Entity<CreditNote>().ToTable(t => t.HasCheckConstraint("CK_CreditNote_Amount_Positive", "\"Amount\" > 0"));
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Money is always decimal(18,2); never let EF fall back to its default precision.
        configurationBuilder.Properties<decimal>().HavePrecision(18, 2);

        if (Database.IsSqlite())
        {
            // SQLite cannot compare or sort DateTimeOffset. All values are UTC, so storing them as
            // binary ticks keeps ORDER BY CreatedAt correct (demo mode only).
            configurationBuilder.Properties<DateTimeOffset>().HaveConversion<DateTimeOffsetToBinaryConverter>();
        }
    }
}
