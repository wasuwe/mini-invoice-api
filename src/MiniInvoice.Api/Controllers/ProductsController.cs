using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniInvoice.Api.Security;
using MiniInvoice.Application.Common;
using MiniInvoice.Application.Products;

namespace MiniInvoice.Api.Controllers;

[ApiController]
[Authorize(Policies.Read)]
[Route("api/v1/products")]
[Produces("application/json")]
public sealed class ProductsController(ProductService products) : ControllerBase
{
    /// <summary>Lists products ordered by SKU. <c>search</c> matches SKU or name.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<ProductResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<PagedResult<ProductResponse>> List([FromQuery] PageQuery query, CancellationToken ct) =>
        products.ListAsync(query, ct);

    [HttpGet("{id:guid}", Name = nameof(GetProduct))]
    [ProducesResponseType<ProductResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ProductResponse> GetProduct(Guid id, CancellationToken ct) =>
        products.GetAsync(id, ct);

    [Authorize(Policies.ManageProducts)]
    [HttpPost]
    [ProducesResponseType<ProductResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(ProductRequest request, CancellationToken ct)
    {
        var created = await products.CreateAsync(request, ct);
        return CreatedAtRoute(nameof(GetProduct), new { id = created.Id }, created);
    }

    [Authorize(Policies.ManageProducts)]
    [HttpPut("{id:guid}")]
    [ProducesResponseType<ProductResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ProductResponse> Update(Guid id, ProductRequest request, CancellationToken ct) =>
        products.UpdateAsync(id, request, ct);

    /// <summary>Deletes a product that no invoice uses. Returns 409 once invoices reference it; deactivate it instead.</summary>
    [Authorize(Policies.ManageProducts)]
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await products.DeleteAsync(id, ct);
        return NoContent();
    }

    /// <summary>Hides the product from new invoices. Existing invoices keep their copied details.</summary>
    [Authorize(Policies.ManageProducts)]
    [HttpPost("{id:guid}/deactivate")]
    [ProducesResponseType<ProductResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ProductResponse> Deactivate(Guid id, CancellationToken ct) =>
        products.SetActiveAsync(id, isActive: false, ct);

    [Authorize(Policies.ManageProducts)]
    [HttpPost("{id:guid}/activate")]
    [ProducesResponseType<ProductResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ProductResponse> Activate(Guid id, CancellationToken ct) =>
        products.SetActiveAsync(id, isActive: true, ct);
}
