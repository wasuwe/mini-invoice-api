using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using MiniInvoice.Application.Common;
using MiniInvoice.Infrastructure.Audit;
using MiniInvoice.Domain.CreditNotes;
using MiniInvoice.Domain.Customers;
using MiniInvoice.Domain.Documents;
using MiniInvoice.Domain.Invoices;
using MiniInvoice.Domain.Payments;
using MiniInvoice.Domain.Products;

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

    public DbSet<DocumentSequence> DocumentSequences => Set<DocumentSequence>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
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
