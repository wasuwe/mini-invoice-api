using Microsoft.EntityFrameworkCore;
using MiniInvoice.Application.Common;
using MiniInvoice.Application.Invoices;
using MiniInvoice.Domain.Invoices;

namespace MiniInvoice.Infrastructure.Persistence.Repositories;

internal sealed class InvoiceRepository(AppDbContext db) : IInvoiceRepository
{
    public Task<Invoice?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.Invoices.Include(i => i.Lines).FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

    public Task<PagedResult<Invoice>> ListAsync(PageQuery query, InvoiceStatus? status = null, CancellationToken cancellationToken = default)
    {
        IQueryable<Invoice> invoices = db.Invoices.AsNoTracking();
        if (status is not null)
        {
            invoices = invoices.Where(i => i.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            invoices = invoices.Where(i => i.CustomerName.Contains(term) || i.DocumentNumber!.StartsWith(term));
        }

        return invoices
            .OrderByDescending(i => i.CreatedAt).ThenByDescending(i => i.Id)
            .ToPagedResultAsync(query, cancellationToken);
    }

    public async Task<IReadOnlyList<Invoice>> ListIssuedBetweenAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default) =>
        await db.Invoices.AsNoTracking()
            .Where(i => i.DocumentNumber != null && i.IssueDate >= from && i.IssueDate <= to)
            .OrderBy(i => i.DocumentNumber)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Invoice>> FindManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default) =>
        await db.Invoices.AsNoTracking().Where(i => ids.Contains(i.Id)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Invoice>> ListForDashboardAsync(DateOnly issuedFrom, CancellationToken cancellationToken = default) =>
        await db.Invoices.AsNoTracking()
            .Where(i => i.Status == InvoiceStatus.Draft || i.Status == InvoiceStatus.Issued || i.IssueDate >= issuedFrom)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Invoice>> ListNumberedForCustomerAsync(Guid customerId, CancellationToken cancellationToken = default) =>
        await db.Invoices.AsNoTracking()
            .Where(i => i.CustomerId == customerId && i.DocumentNumber != null)
            .ToListAsync(cancellationToken);

    public Task<bool> AnyForCustomerAsync(Guid customerId, CancellationToken cancellationToken = default) =>
        db.Invoices.AnyAsync(i => i.CustomerId == customerId, cancellationToken);

    public Task<bool> AnyForProductAsync(Guid productId, CancellationToken cancellationToken = default) =>
        db.Set<InvoiceLine>().AnyAsync(l => l.ProductId == productId, cancellationToken);

    public void Add(Invoice invoice) => db.Invoices.Add(invoice);

    public void Remove(Invoice invoice) => db.Invoices.Remove(invoice);
}
