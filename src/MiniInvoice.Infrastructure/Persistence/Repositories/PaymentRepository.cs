using Microsoft.EntityFrameworkCore;
using MiniInvoice.Application.Common;
using MiniInvoice.Application.Payments;
using MiniInvoice.Domain.Payments;

namespace MiniInvoice.Infrastructure.Persistence.Repositories;

internal sealed class PaymentRepository(AppDbContext db) : IPaymentRepository
{
    // Payments never change after they are recorded, so reads do not need tracking.
    public Task<Payment?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public Task<PagedResult<Payment>> ListForInvoiceAsync(Guid invoiceId, PageQuery query, CancellationToken cancellationToken = default) =>
        db.Payments.AsNoTracking()
            .Where(p => p.InvoiceId == invoiceId)
            .OrderBy(p => p.CreatedAt).ThenBy(p => p.Id)
            .ToPagedResultAsync(query, cancellationToken);

    public async Task<IReadOnlyList<Payment>> ListForInvoicesAsync(IReadOnlyCollection<Guid> invoiceIds, CancellationToken cancellationToken = default) =>
        await db.Payments.AsNoTracking().Where(p => invoiceIds.Contains(p.InvoiceId)).ToListAsync(cancellationToken);

    public void Add(Payment payment) => db.Payments.Add(payment);
}

internal sealed class IdempotencyStore(AppDbContext db) : IIdempotencyStore
{
    // No tracking on purpose: after a lost race this context still tracks its own (unsaved)
    // record with the same key, and identity resolution would hand that back instead of the winner's.
    public Task<IdempotencyRecord?> FindAsync(string key, CancellationToken cancellationToken = default) =>
        db.IdempotencyRecords.AsNoTracking().FirstOrDefaultAsync(r => r.Key == key, cancellationToken);

    public void Add(IdempotencyRecord record) => db.IdempotencyRecords.Add(record);
}
