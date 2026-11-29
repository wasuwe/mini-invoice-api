using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniInvoice.Api.Security;
using MiniInvoice.Application.Approvals;
using MiniInvoice.Application.Common;
using MiniInvoice.Domain.Approvals;

namespace MiniInvoice.Api.Controllers;

[ApiController]
[Route("api/v1/approvals")]
[Produces("application/json")]
public sealed class ApprovalsController(ApprovalService approvals) : ControllerBase
{
    /// <summary>Approval requests, newest first; filter by status and/or invoice.</summary>
    [HttpGet]
    [Authorize(Policies.Read)]
    [ProducesResponseType<PagedResult<ApprovalResponse>>(StatusCodes.Status200OK)]
    public Task<PagedResult<ApprovalResponse>> List([FromQuery] ApprovalStatus? status, [FromQuery] Guid? invoiceId, [FromQuery] PageQuery query, CancellationToken ct) =>
        approvals.ListAsync(status, invoiceId, query, ct);

    /// <summary>Asks for approval to void an invoice or issue a credit note above the limit.</summary>
    [HttpPost]
    [Authorize(Policies.Accounting)]
    [ProducesResponseType<ApprovalResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(ApprovalCreateRequest request, CancellationToken ct)
    {
        var created = await approvals.RequestAsync(request, ct);
        return Created($"/api/v1/approvals?invoiceId={created.InvoiceId}", created);
    }

    /// <summary>Approves and carries out the action. The requester cannot approve their own request (403).</summary>
    [HttpPost("{id:guid}/approve")]
    [Authorize(Policies.Accounting)]
    [ProducesResponseType<ApprovalResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ApprovalResponse> Approve(Guid id, ApprovalDecision decision, CancellationToken ct) => approvals.ApproveAsync(id, decision, ct);

    /// <summary>Rejects a request (the requester may use this to withdraw it). A reason is required.</summary>
    [HttpPost("{id:guid}/reject")]
    [Authorize(Policies.Accounting)]
    [ProducesResponseType<ApprovalResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ApprovalResponse> Reject(Guid id, ApprovalDecision decision, CancellationToken ct) => approvals.RejectAsync(id, decision, ct);
}
