using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniInvoice.Api.Security;
using MiniInvoice.Application.Common;
using MiniInvoice.Application.CreditNotes;

namespace MiniInvoice.Api.Controllers;

[ApiController]
[Authorize(Policies.Read)]
[Route("api/v1/invoices/{invoiceId:guid}/credit-notes")]
[Produces("application/json")]
public sealed class CreditNotesController(CreditNoteService creditNotes) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<PagedResult<CreditNoteResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<PagedResult<CreditNoteResponse>> List(Guid invoiceId, [FromQuery] PageQuery query, CancellationToken ct) =>
        creditNotes.ListAsync(invoiceId, query, ct);

    /// <summary>
    /// Issues a credit note (ใบลดหนี้, CN-yyyyMM-NNNN) for part or all of an issued invoice. The amount
    /// includes VAT; the invoice's balance drops by the same amount.
    /// </summary>
    [Authorize(Policies.Accounting)]
    [HttpPost]
    [ProducesResponseType<CreditNoteResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Issue(Guid invoiceId, CreditNoteRequest request, CancellationToken ct)
    {
        var created = await creditNotes.IssueAsync(invoiceId, request, ct);
        return Created($"/api/v1/invoices/{invoiceId}/credit-notes", created);
    }
}
