using MiniInvoice.Application.Common;
using MiniInvoice.Domain.Customers;

namespace MiniInvoice.Application.Customers;

public interface ICustomerRepository
{
    Task<Customer?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>True when another customer (not <paramref name="excludeId"/>) has the same tax ID and branch.</summary>
    Task<bool> ExistsAsync(string taxId, string branchCode, Guid? excludeId, CancellationToken cancellationToken = default);

    /// <summary>Lists customers ordered by name; <see cref="PageQuery.Search"/> matches name or tax ID.</summary>
    Task<PagedResult<Customer>> ListAsync(PageQuery query, CancellationToken cancellationToken = default);

    void Add(Customer customer);

    void Remove(Customer customer);
}
