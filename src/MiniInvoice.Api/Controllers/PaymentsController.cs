using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniInvoice.Api.Security;
using MiniInvoice.Application.Common;
using MiniInvoice.Application.Payments;

namespace MiniInvoice.Api.Controllers;

[ApiController]
[Authorize(Policies.Read)]
[Route("api/v1/invoices/{invoiceId:guid}/payments")]
[Produces("application/json")]
public sealed class PaymentsController(PaymentService payments) : ControllerBase
{
    private const string ReplayedHeader = "Idempotent-Replayed";

    [HttpGet]
    [ProducesResponseType<PagedResult<PaymentResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<PagedResult<PaymentResponse>> List(Guid invoiceId, [FromQuery] PageQuery query, CancellationToken ct) =>
        payments.ListAsync(invoiceId, query, ct);

    [HttpGet("{paymentId:guid}", Name = nameof(GetPayment))]
    [ProducesResponseType<PaymentResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<PaymentResponse> GetPayment(Guid invoiceId, Guid paymentId, CancellationToken ct) =>
        payments.GetAsync(invoiceId, paymentId, ct);

    /// <summary>
    /// Records a payment and issues its receipt number. Send a new <c>Idempotency-Key</c> (e.g. a UUID)
    /// for each payment and reuse it when retrying: a retry returns the original payment with
    /// <c>Idempotent-Replayed: true</c> instead of recording it twice.
    /// </summary>
    [Authorize(Policies.Accounting)]
    [HttpPost]
    [ProducesResponseType<PaymentResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Record(
        Guid invoiceId,
        [FromHeader(Name = PaymentService.IdempotencyKeyField)] string? idempotencyKey,
        PaymentRequest request,
        CancellationToken ct)
    {
        var result = await payments.RecordAsync(invoiceId, idempotencyKey, request, ct);
        if (result.Replayed)
        {
            Response.Headers[ReplayedHeader] = "true";
        }

        return CreatedAtRoute(nameof(GetPayment), new { invoiceId, paymentId = result.Payment.Id }, result.Payment);
    }
}
