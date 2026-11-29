using FluentValidation;
using MiniInvoice.Application.Common;
using MiniInvoice.Application.Invoices;
using MiniInvoice.Domain.Common;
using MiniInvoice.Domain.Customers;

namespace MiniInvoice.Application.Customers;

public sealed class CustomerService(
    ICustomerRepository customers,
    IInvoiceRepository invoices,
    IUnitOfWork unitOfWork,
    IValidator<CustomerRequest> validator,
    IValidator<PageQuery> pageValidator,
    TimeProvider clock)
{
    private const string Resource = "Customer";

    public async Task<PagedResult<CustomerResponse>> ListAsync(PageQuery query, CancellationToken ct = default)
    {
        await pageValidator.EnsureValidAsync(query, ct);
        var page = await customers.ListAsync(query, ct);
        return page.Map(CustomerResponse.From);
    }

    public async Task<CustomerResponse> GetAsync(Guid id, CancellationToken ct = default) =>
        CustomerResponse.From(await FindOrThrowAsync(id, ct));

    public async Task<CustomerResponse> CreateAsync(CustomerRequest request, CancellationToken ct = default)
    {
        await validator.EnsureValidAsync(request, ct);
        var branch = request.BranchCode ?? BranchCode.HeadOffice;
        await EnsureUniqueAsync(request.TaxId, branch, excludeId: null, ct);

        var customer = new Customer(
            request.Name, request.TaxId, branch, request.Address, request.Email, request.Phone, clock.GetUtcNow());

        customers.Add(customer);
        await unitOfWork.SaveChangesAsync(ct);
        return CustomerResponse.From(customer);
    }

    public async Task<CustomerResponse> UpdateAsync(Guid id, CustomerRequest request, CancellationToken ct = default)
    {
        await validator.EnsureValidAsync(request, ct);
        var customer = await FindOrThrowAsync(id, ct);
        var branch = request.BranchCode ?? BranchCode.HeadOffice;
        await EnsureUniqueAsync(request.TaxId, branch, excludeId: id, ct);

        customer.Update(
            request.Name, request.TaxId, branch, request.Address, request.Email, request.Phone, clock.GetUtcNow());

        await unitOfWork.SaveChangesAsync(ct);
        return CustomerResponse.From(customer);
    }

    /// <summary>
    /// Deletes a customer that no invoice uses yet. Once invoices reference it, deleting is
    /// refused with a conflict and the customer should be deactivated instead.
    /// </summary>
    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var customer = await FindOrThrowAsync(id, ct);
        if (await invoices.AnyForCustomerAsync(id, ct))
        {
            throw new ConflictException(
                $"Customer {id} is used by invoices and cannot be deleted. Deactivate it instead.");
        }

        customers.Remove(customer);
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>Turns the customer on or off for new invoices. Existing invoices are unaffected.</summary>
    public async Task<CustomerResponse> SetActiveAsync(Guid id, bool isActive, CancellationToken ct = default)
    {
        var customer = await FindOrThrowAsync(id, ct);
        customer.SetActive(isActive, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
        return CustomerResponse.From(customer);
    }

    private async Task<Customer> FindOrThrowAsync(Guid id, CancellationToken ct) =>
        await customers.FindAsync(id, ct) ?? throw new NotFoundException(Resource, id);

    private async Task EnsureUniqueAsync(string taxId, string branch, Guid? excludeId, CancellationToken ct)
    {
        if (await customers.ExistsAsync(taxId, branch, excludeId, ct))
        {
            throw new ConflictException($"A customer with tax ID {taxId} and branch {branch} already exists.");
        }
    }
}
