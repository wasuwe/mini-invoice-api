using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniInvoice.Api.Security;
using MiniInvoice.Application.Common;
using MiniInvoice.Application.Customers;

namespace MiniInvoice.Api.Controllers;

[ApiController]
[Authorize(Policies.Read)]
[Route("api/v1/customers")]
[Produces("application/json")]
public sealed class CustomersController(CustomerService customers) : ControllerBase
{
    /// <summary>Lists customers ordered by name. <c>search</c> matches name or the start of the tax ID.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<CustomerResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<PagedResult<CustomerResponse>> List([FromQuery] PageQuery query, CancellationToken ct) =>
        customers.ListAsync(query, ct);

    [HttpGet("{id:guid}", Name = nameof(GetCustomer))]
    [ProducesResponseType<CustomerResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<CustomerResponse> GetCustomer(Guid id, CancellationToken ct) =>
        customers.GetAsync(id, ct);

    [Authorize(Policies.ManageCustomers)]
    [HttpPost]
    [ProducesResponseType<CustomerResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(CustomerRequest request, CancellationToken ct)
    {
        var created = await customers.CreateAsync(request, ct);
        return CreatedAtRoute(nameof(GetCustomer), new { id = created.Id }, created);
    }

    [Authorize(Policies.ManageCustomers)]
    [HttpPut("{id:guid}")]
    [ProducesResponseType<CustomerResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<CustomerResponse> Update(Guid id, CustomerRequest request, CancellationToken ct) =>
        customers.UpdateAsync(id, request, ct);

    /// <summary>Deletes a customer that no invoice uses. Returns 409 once invoices reference it; deactivate it instead.</summary>
    [Authorize(Policies.ManageCustomers)]
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await customers.DeleteAsync(id, ct);
        return NoContent();
    }

    /// <summary>Hides the customer from new invoices. Existing invoices keep their copied details.</summary>
    [Authorize(Policies.ManageCustomers)]
    [HttpPost("{id:guid}/deactivate")]
    [ProducesResponseType<CustomerResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<CustomerResponse> Deactivate(Guid id, CancellationToken ct) =>
        customers.SetActiveAsync(id, isActive: false, ct);

    [Authorize(Policies.ManageCustomers)]
    [HttpPost("{id:guid}/activate")]
    [ProducesResponseType<CustomerResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<CustomerResponse> Activate(Guid id, CancellationToken ct) =>
        customers.SetActiveAsync(id, isActive: true, ct);
}
