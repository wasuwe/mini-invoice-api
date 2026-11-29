using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MiniInvoice.Domain.Products;

namespace MiniInvoice.Infrastructure.Persistence.Configurations;

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("Product");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();

        builder.Property(p => p.Sku).HasMaxLength(Product.SkuMaxLength).IsUnicode(false).IsRequired();
        builder.Property(p => p.Name).HasMaxLength(Product.NameMaxLength).IsRequired();
        builder.Property(p => p.Unit).HasMaxLength(Product.UnitMaxLength).IsRequired();
        builder.Property(p => p.UnitPrice);

        builder.HasIndex(p => p.Sku).IsUnique();
        builder.ToTable(t => t.HasCheckConstraint("CK_Product_UnitPrice_NonNegative", "[UnitPrice] >= 0"));
    }
}
