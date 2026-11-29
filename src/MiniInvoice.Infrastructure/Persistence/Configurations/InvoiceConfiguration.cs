using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MiniInvoice.Domain.Common;
using MiniInvoice.Domain.Customers;
using MiniInvoice.Domain.Invoices;
using MiniInvoice.Domain.Products;

namespace MiniInvoice.Infrastructure.Persistence.Configurations;

internal sealed class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    public void Configure(EntityTypeBuilder<Invoice> builder)
    {
        builder.ToTable("Invoice");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedNever();

        builder.Property(i => i.Status).HasConversion<byte>();
        builder.Property(i => i.VatMode).HasConversion<byte>();
        builder.Property(i => i.DocumentNumber).HasMaxLength(20).IsUnicode(false);

        builder.Property(i => i.CustomerName).HasMaxLength(Customer.NameMaxLength).IsRequired();
        builder.Property(i => i.CustomerTaxId).HasMaxLength(ThaiTaxId.Length).IsFixedLength().IsUnicode(false).IsRequired();
        builder.Property(i => i.CustomerBranchCode).HasMaxLength(BranchCode.Length).IsFixedLength().IsUnicode(false).IsRequired();
        builder.Property(i => i.CustomerAddress).HasMaxLength(Customer.AddressMaxLength);
        builder.Property(i => i.Notes).HasMaxLength(Invoice.NotesMaxLength);

        // Rates are percentages such as 7.00 or 1.50, not money.
        builder.Property(i => i.VatRate).HasPrecision(5, 2);
        builder.Property(i => i.WithholdingTaxRate).HasPrecision(5, 2);

        builder.Property(i => i.RowVersion).IsRowVersion();

        // Restrict: a customer with invoices cannot be deleted, only deactivated.
        builder.HasOne<Customer>().WithMany().HasForeignKey(i => i.CustomerId).OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(i => i.Lines).WithOne().HasForeignKey(l => l.InvoiceId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(i => i.Lines).HasField("_lines").UsePropertyAccessMode(PropertyAccessMode.Field);

        // Backstop for the sequence: a document number can never be used twice.
        builder.HasIndex(i => i.DocumentNumber).IsUnique().HasFilter("[DocumentNumber] IS NOT NULL");
        builder.HasIndex(i => i.CustomerId);
        builder.HasIndex(i => i.CreatedAt);
    }
}

internal sealed class InvoiceLineConfiguration : IEntityTypeConfiguration<InvoiceLine>
{
    public void Configure(EntityTypeBuilder<InvoiceLine> builder)
    {
        builder.ToTable("InvoiceLine");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();

        builder.Property(l => l.Description).HasMaxLength(InvoiceLine.DescriptionMaxLength).IsRequired();
        builder.Property(l => l.Unit).HasMaxLength(InvoiceLine.UnitMaxLength).IsRequired();
        builder.Property(l => l.Quantity).HasPrecision(18, 4);

        builder.HasOne<Product>().WithMany().HasForeignKey(l => l.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(l => new { l.InvoiceId, l.LineNumber }).IsUnique();
    }
}
