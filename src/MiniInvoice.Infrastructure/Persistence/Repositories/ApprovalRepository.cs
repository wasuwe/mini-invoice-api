using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MiniInvoice.Application.Approvals;
using MiniInvoice.Application.Common;
using MiniInvoice.Domain.Approvals;
using MiniInvoice.Domain.Invoices;

namespace MiniInvoice.Infrastructure.Persistence.Repositories;

internal sealed class ApprovalRepository(AppDbContext db) : IApprovalRepository
{
    public Task<ApprovalRequest?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.ApprovalRequests.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public Task<bool> AnyPendingAsync(Guid invoiceId, ApprovalKind kind, CancellationToken cancellationToken = default) =>
        db.ApprovalRequests.AnyAsync(a => a.InvoiceId == invoiceId && a.Kind == kind && a.Status == ApprovalStatus.Pending, cancellationToken);

    public async Task<IReadOnlyList<ApprovalRequest>> PendingForInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken = default) =>
        await db.ApprovalRequests.Where(a => a.InvoiceId == invoiceId && a.Status == ApprovalStatus.Pending).ToListAsync(cancellationToken);

    public Task<PagedResult<ApprovalRequest>> ListAsync(ApprovalStatus? status, Guid? invoiceId, PageQuery query, CancellationToken cancellationToken = default)
    {
        IQueryable<ApprovalRequest> requests = db.ApprovalRequests.AsNoTracking();
        if (status is not null)
        {
            requests = requests.Where(a => a.Status == status);
        }

        if (invoiceId is not null)
        {
            requests = requests.Where(a => a.InvoiceId == invoiceId);
        }

        return requests.OrderByDescending(a => a.RequestedAt).ThenByDescending(a => a.Id).ToPagedResultAsync(query, cancellationToken);
    }

    public void Add(ApprovalRequest request) => db.ApprovalRequests.Add(request);
}

internal sealed class ApprovalRequestConfiguration : IEntityTypeConfiguration<ApprovalRequest>
{
    public void Configure(EntityTypeBuilder<ApprovalRequest> builder)
    {
        builder.ToTable("ApprovalRequest");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Kind).HasConversion<byte>();
        builder.Property(a => a.Status).HasConversion<byte>();
        builder.Property(a => a.InvoiceNumber).HasMaxLength(20).IsUnicode(false).IsRequired();
        builder.Property(a => a.Reason).HasMaxLength(ApprovalRequest.ReasonMaxLength).IsRequired();
        builder.Property(a => a.RequestedByName).HasMaxLength(100).IsRequired();
        builder.Property(a => a.DecidedByName).HasMaxLength(100);
        builder.Property(a => a.DecisionNote).HasMaxLength(ApprovalRequest.ReasonMaxLength);
        builder.Property(a => a.ResultReference).HasMaxLength(20).IsUnicode(false);
        builder.Property(a => a.RowVersion).IsRowVersion();

        builder.HasOne<Invoice>().WithMany().HasForeignKey(a => a.InvoiceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(a => new { a.Status, a.RequestedAt });
        builder.HasIndex(a => new { a.InvoiceId, a.Kind, a.Status });
    }
}
