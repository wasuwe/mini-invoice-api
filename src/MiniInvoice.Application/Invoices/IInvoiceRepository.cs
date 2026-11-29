using MiniInvoice.Application.Common;
using MiniInvoice.Domain.Invoices;

namespace MiniInvoice.Application.Invoices;

public interface IInvoiceRepository
{
    /// <summary>Loads the invoice with its lines, tracked for update.</summary>
    Task<Invoice?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Newest first; <see cref="PageQuery.Search"/> matches customer name or document number.</summary>
    Task<PagedResult<Invoice>> ListAsync(PageQuery query, InvoiceStatus? status = null, CancellationToken cancellationToken = default);

    /// <summary>Numbered invoices (any status after draft) issued on Thai dates from..to inclusive. Read-only.</summary>
    Task<IReadOnlyList<Invoice>> ListIssuedBetweenAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    /// <summary>Several invoices by id, read-only (no lines).</summary>
    Task<IReadOnlyList<Invoice>> FindManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default);

    /// <summary>Drafts, open (issued) invoices and anything issued on or after <paramref name="issuedFrom"/>. Read-only, no lines.</summary>
    Task<IReadOnlyList<Invoice>> ListForDashboardAsync(DateOnly issuedFrom, CancellationToken cancellationToken = default);

    /// <summary>A customer's numbered invoices (issued, paid, void). Read-only, no lines.</summary>
    Task<IReadOnlyList<Invoice>> ListNumberedForCustomerAsync(Guid customerId, CancellationToken cancellationToken = default);

    Task<bool> AnyForCustomerAsync(Guid customerId, CancellationToken cancellationToken = default);

    Task<bool> AnyForProductAsync(Guid productId, CancellationToken cancellationToken = default);

    void Add(Invoice invoice);

    void Remove(Invoice invoice);
}
