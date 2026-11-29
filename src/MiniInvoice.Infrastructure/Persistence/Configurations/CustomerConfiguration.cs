using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MiniInvoice.Domain.Common;
using MiniInvoice.Domain.Customers;

namespace MiniInvoice.Infrastructure.Persistence.Configurations;

internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("Customer");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();

        builder.Property(c => c.Name).HasMaxLength(Customer.NameMaxLength).IsRequired();
        builder.Property(c => c.TaxId).HasMaxLength(ThaiTaxId.Length).IsFixedLength().IsUnicode(false).IsRequired();
        builder.Property(c => c.BranchCode).HasMaxLength(BranchCode.Length).IsFixedLength().IsUnicode(false).IsRequired();
        builder.Property(c => c.Address).HasMaxLength(Customer.AddressMaxLength);
        builder.Property(c => c.Email).HasMaxLength(Customer.EmailMaxLength).IsUnicode(false);
        builder.Property(c => c.Phone).HasMaxLength(Customer.PhoneMaxLength).IsUnicode(false);

        // One legal entity (tax ID + branch) may be registered only once.
        builder.HasIndex(c => new { c.TaxId, c.BranchCode }).IsUnique();
        builder.HasIndex(c => c.Name);
    }
}
