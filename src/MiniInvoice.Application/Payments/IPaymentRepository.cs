using MiniInvoice.Application.Common;
using MiniInvoice.Domain.Payments;

namespace MiniInvoice.Application.Payments;

public interface IPaymentRepository
{
    Task<Payment?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Payments of one invoice, oldest first.</summary>
    Task<PagedResult<Payment>> ListForInvoiceAsync(Guid invoiceId, PageQuery query, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Payment>> ListForInvoicesAsync(IReadOnlyCollection<Guid> invoiceIds, CancellationToken cancellationToken = default);

    void Add(Payment payment);
}
