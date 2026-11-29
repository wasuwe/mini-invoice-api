using Microsoft.AspNetCore.Mvc;
using MiniInvoice.Application.Common;
using MiniInvoice.Application.Invoices;

namespace MiniInvoice.Api.Controllers;

[ApiController]
[Route("api/v1/invoices")]
[Produces("application/json")]
public sealed class InvoicesController(InvoiceService invoices) : ControllerBase
{
    /// <summary>Lists invoices, newest first. <c>search</c> matches customer name or the start of the document number.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<InvoiceSummaryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<PagedResult<InvoiceSummaryResponse>> List([FromQuery] PageQuery query, CancellationToken ct) =>
        invoices.ListAsync(query, ct);

    [HttpGet("{id:guid}", Name = nameof(GetInvoice))]
    [ProducesResponseType<InvoiceResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<InvoiceResponse> GetInvoice(Guid id, CancellationToken ct) =>
        invoices.GetAsync(id, ct);

    /// <summary>Creates a draft. Customer details and product prices are copied onto the invoice; totals are calculated.</summary>
    [HttpPost]
    [ProducesResponseType<InvoiceResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateDraft(InvoiceRequest request, CancellationToken ct)
    {
        var created = await invoices.CreateDraftAsync(request, ct);
        return CreatedAtRoute(nameof(GetInvoice), new { id = created.Id }, created);
    }

    /// <summary>Replaces a draft completely (header and all lines).</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<InvoiceResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<InvoiceResponse> UpdateDraft(Guid id, InvoiceRequest request, CancellationToken ct) =>
        invoices.UpdateDraftAsync(id, request, ct);

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteDraft(Guid id, CancellationToken ct)
    {
        await invoices.DeleteDraftAsync(id, ct);
        return NoContent();
    }
}
