using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniInvoice.Api.Security;
using MiniInvoice.Application.Common;
using MiniInvoice.Application.Invoices;
using MiniInvoice.Domain.Invoices;

namespace MiniInvoice.Api.Controllers;

[ApiController]
[Authorize(Policies.Read)]
[Route("api/v1/invoices")]
[Produces("application/json")]
public sealed class InvoicesController(InvoiceService invoices) : ControllerBase
{
    /// <summary>Lists invoices, newest first. <c>search</c> matches customer name or the start of the document number.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<InvoiceSummaryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<PagedResult<InvoiceSummaryResponse>> List([FromQuery] PageQuery query, [FromQuery] InvoiceStatus? status, CancellationToken ct) =>
        invoices.ListAsync(query, status, ct);

    [HttpGet("{id:guid}", Name = nameof(GetInvoice))]
    [ProducesResponseType<InvoiceResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<InvoiceResponse> GetInvoice(Guid id, CancellationToken ct) =>
        invoices.GetAsync(id, ct);

    /// <summary>Creates a draft. Customer details and product prices are copied onto the invoice; totals are calculated.</summary>
    [Authorize(Policies.EditDrafts)]
    [HttpPost]
    [ProducesResponseType<InvoiceResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateDraft(InvoiceRequest request, CancellationToken ct)
    {
        var created = await invoices.CreateDraftAsync(request, ct);
        return CreatedAtRoute(nameof(GetInvoice), new { id = created.Id }, created);
    }

    /// <summary>Replaces a draft completely (header and all lines).</summary>
    [Authorize(Policies.EditDrafts)]
    [HttpPut("{id:guid}")]
    [ProducesResponseType<InvoiceResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<InvoiceResponse> UpdateDraft(Guid id, InvoiceRequest request, CancellationToken ct) =>
        invoices.UpdateDraftAsync(id, request, ct);

    /// <summary>
    /// Issues a draft: assigns the next document number for the month (e.g. INV-202611-0001)
    /// and locks the invoice against edits. Returns 409 if it is not a draft.
    /// </summary>
    [Authorize(Policies.Accounting)]
    [HttpPost("{id:guid}/issue")]
    [ProducesResponseType<InvoiceResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<InvoiceResponse> Issue(Guid id, CancellationToken ct) =>
        invoices.IssueAsync(id, ct);

    /// <summary>Voids an issued invoice that has no payments. The document number is kept, not reused.</summary>
    [Authorize(Policies.Accounting)]
    [HttpPost("{id:guid}/void")]
    [ProducesResponseType<InvoiceResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<InvoiceResponse> Void(Guid id, VoidInvoiceRequest request, CancellationToken ct) =>
        invoices.VoidAsync(id, request, ct);

    /// <summary>
    /// Thai invoice / tax invoice as an A4 PDF. Drafts carry a "ฉบับร่าง" watermark and void
    /// invoices a "ยกเลิก" watermark.
    /// </summary>
    [HttpGet("{id:guid}/pdf")]
    [Produces("application/pdf")]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, "application/pdf")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Pdf(Guid id, [FromServices] InvoiceDocumentService documents, CancellationToken ct)
    {
        var document = await documents.RenderPdfAsync(id, ct);

        // Inline so a browser shows it; the file name is used when the user saves it.
        Response.Headers.ContentDisposition = $"inline; filename=\"{document.FileName}\"";
        return File(document.Content, document.ContentType);
    }

    /// <summary>What happened to the invoice, oldest first (from the MongoDB audit log).</summary>
    [HttpGet("{id:guid}/audit")]
    [ProducesResponseType<PagedResult<AuditEntryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<PagedResult<AuditEntryResponse>> Audit(Guid id, [FromQuery] PageQuery query, CancellationToken ct) =>
        invoices.AuditTrailAsync(id, query, ct);

    [Authorize(Policies.EditDrafts)]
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
