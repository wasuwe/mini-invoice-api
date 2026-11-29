using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MiniInvoice.Application.Common;
using MiniInvoice.Domain.CreditNotes;
using MiniInvoice.Domain.Invoices;
using MiniInvoice.Domain.Payments;

namespace MiniInvoice.Infrastructure.Persistence.Configurations;

internal sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("Payment", t => t.HasCheckConstraint("CK_Payment_Amount_Positive", "[Amount] > 0"));
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();

        builder.Property(p => p.ReceiptNumber).HasMaxLength(20).IsUnicode(false).IsRequired();
        builder.Property(p => p.Method).HasConversion<byte>();
        builder.Property(p => p.Reference).HasMaxLength(Payment.ReferenceMaxLength);

        builder.HasOne<Invoice>().WithMany().HasForeignKey(p => p.InvoiceId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(p => p.ReceiptNumber).IsUnique();
        builder.HasIndex(p => new { p.InvoiceId, p.CreatedAt });
    }
}

internal sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ToTable("IdempotencyRecord");

        // The primary key is what makes a racing duplicate fail instead of creating a second payment.
        builder.HasKey(r => r.Key);
        builder.Property(r => r.Key).HasMaxLength(IdempotencyRecord.KeyMaxLength).IsUnicode(false);
        builder.Property(r => r.RequestHash).HasMaxLength(64).IsFixedLength().IsUnicode(false).IsRequired();
    }
}

internal sealed class CreditNoteConfiguration : IEntityTypeConfiguration<CreditNote>
{
    public void Configure(EntityTypeBuilder<CreditNote> builder)
    {
        builder.ToTable("CreditNote", t => t.HasCheckConstraint("CK_CreditNote_Amount_Positive", "[Amount] > 0"));
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();

        builder.Property(c => c.DocumentNumber).HasMaxLength(20).IsUnicode(false).IsRequired();
        builder.Property(c => c.Reason).HasMaxLength(CreditNote.ReasonMaxLength).IsRequired();

        builder.HasOne<Invoice>().WithMany().HasForeignKey(c => c.InvoiceId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(c => c.DocumentNumber).IsUnique();
        builder.HasIndex(c => c.IssueDate);
        builder.HasIndex(c => new { c.InvoiceId, c.CreatedAt });
    }
}
