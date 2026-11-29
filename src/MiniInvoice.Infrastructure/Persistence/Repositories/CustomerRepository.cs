using Microsoft.EntityFrameworkCore;
using MiniInvoice.Application.Common;
using MiniInvoice.Application.Customers;
using MiniInvoice.Domain.Customers;

namespace MiniInvoice.Infrastructure.Persistence.Repositories;

internal sealed class CustomerRepository(AppDbContext db) : ICustomerRepository
{
    public Task<Customer?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.Customers.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public Task<bool> ExistsAsync(string taxId, string branchCode, Guid? excludeId, CancellationToken cancellationToken = default) =>
        db.Customers.AnyAsync(
            c => c.TaxId == taxId && c.BranchCode == branchCode && (excludeId == null || c.Id != excludeId),
            cancellationToken);

    public Task<PagedResult<Customer>> ListAsync(PageQuery query, CancellationToken cancellationToken = default)
    {
        IQueryable<Customer> customers = db.Customers.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            customers = customers.Where(c => c.Name.Contains(term) || c.TaxId.StartsWith(term));
        }

        return customers
            .OrderBy(c => c.Name).ThenBy(c => c.Id)
            .ToPagedResultAsync(query, cancellationToken);
    }

    public void Add(Customer customer) => db.Customers.Add(customer);

    public void Remove(Customer customer) => db.Customers.Remove(customer);
}
