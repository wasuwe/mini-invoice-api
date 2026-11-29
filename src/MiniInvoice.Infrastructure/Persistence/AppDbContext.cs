using Microsoft.EntityFrameworkCore;
using MiniInvoice.Domain.Customers;
using MiniInvoice.Domain.Documents;
using MiniInvoice.Domain.Invoices;
using MiniInvoice.Domain.Products;

namespace MiniInvoice.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<Product> Products => Set<Product>();

    public DbSet<Invoice> Invoices => Set<Invoice>();

    public DbSet<DocumentSequence> DocumentSequences => Set<DocumentSequence>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Money is always decimal(18,2); never let EF fall back to its default precision.
        configurationBuilder.Properties<decimal>().HavePrecision(18, 2);
    }
}
