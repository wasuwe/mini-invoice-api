using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MiniInvoice.Domain.Documents;

namespace MiniInvoice.Infrastructure.Persistence.Configurations;

internal sealed class DocumentSequenceConfiguration : IEntityTypeConfiguration<DocumentSequence>
{
    public void Configure(EntityTypeBuilder<DocumentSequence> builder)
    {
        builder.ToTable("DocumentSequence");
        builder.HasKey(s => new { s.DocumentType, s.Period });

        builder.Property(s => s.DocumentType).HasConversion<byte>();
        builder.Property(s => s.Period).HasMaxLength(6).IsFixedLength().IsUnicode(false);
        builder.Property(s => s.LastNumber);
    }
}
