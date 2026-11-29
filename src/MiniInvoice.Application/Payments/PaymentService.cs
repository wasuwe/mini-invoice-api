using System.Globalization;
using FluentValidation;
using FluentValidation.Results;
using MiniInvoice.Application.Common;
using MiniInvoice.Application.Invoices;
using MiniInvoice.Domain.Documents;
using MiniInvoice.Domain.Invoices;
using MiniInvoice.Domain.Payments;

namespace MiniInvoice.Application.Payments;

public sealed class PaymentService(
    IPaymentRepository payments,
    IInvoiceRepository invoices,
    IIdempotencyStore idempotency,
    IDocumentNumberGenerator documentNumbers,
    IUnitOfWork unitOfWork,
    IAuditLog audit,
    IValidator<PaymentRequest> validator,
    IValidator<PageQuery> pageValidator,
    TimeProvider clock)
{
    public const string IdempotencyKeyField = "Idempotency-Key";

    public async Task<PagedResult<PaymentResponse>> ListAsync(Guid invoiceId, PageQuery query, CancellationToken ct = default)
    {
        await pageValidator.EnsureValidAsync(query, ct);
        _ = await invoices.FindAsync(invoiceId, ct) ?? throw new NotFoundException("Invoice", invoiceId);
        return (await payments.ListForInvoiceAsync(invoiceId, query, ct)).Map(PaymentResponse.From);
    }

    public async Task<PaymentResponse> GetAsync(Guid invoiceId, Guid paymentId, CancellationToken ct = default)
    {
        var payment = await payments.FindAsync(paymentId, ct);
        return payment is null || payment.InvoiceId != invoiceId
            ? throw new NotFoundException("Payment", paymentId)
            : PaymentResponse.From(payment);
    }

    /// <summary>
    /// Records a payment and its receipt number. Retrying with the same <paramref name="idempotencyKey"/>
    /// and the same request returns the first payment instead of charging twice; reusing the key for a
    /// different request is rejected.
    /// </summary>
    public async Task<RecordPaymentResult> RecordAsync(
        Guid invoiceId, string? idempotencyKey, PaymentRequest request, CancellationToken ct = default)
    {
        if (!IdempotencyRecord.IsValidKey(idempotencyKey))
        {
            throw new ValidationException([new ValidationFailure(IdempotencyKeyField,
                $"The {IdempotencyKeyField} header is required: 1-{IdempotencyRecord.KeyMaxLength} printable ASCII characters, e.g. a new UUID per payment.")]);
        }

        await validator.EnsureValidAsync(request, ct);
        var requestHash = HashOf(invoiceId, request);

        if (await ReplayAsync(idempotencyKey!, requestHash, ct) is { } earlier)
        {
            return earlier;
        }

        var now = clock.GetUtcNow();
        Invoice invoice = null!;
        Payment payment = null!;
        try
        {
            await unitOfWork.ExecuteInTransactionAsync(async txCt =>
            {
                // Loaded and checked on every attempt, so a retried transaction sees the current balance.
                invoice = await invoices.FindAsync(invoiceId, txCt) ?? throw new NotFoundException("Invoice", invoiceId);
                EnsurePayable(invoice, request);

                var receiptNumber = await documentNumbers.NextAsync(DocumentType.Receipt, now, txCt);
                payment = new Payment(invoice.Id, receiptNumber, request.Amount, request.PaidOn, request.Method, request.Reference, now);

                invoice.ApplyPayment(payment.Amount, now);
                payments.Add(payment);
                idempotency.Add(new IdempotencyRecord(idempotencyKey!, requestHash, payment.Id, now));
                audit.Record(new AuditEntry("Invoice", invoice.Id.ToString(), "PaymentRecorded", now, new Dictionary<string, string>
                {
                    ["paymentId"] = payment.Id.ToString(),
                    ["receiptNumber"] = payment.ReceiptNumber,
                    ["amount"] = payment.Amount.ToString(CultureInfo.InvariantCulture),
                    ["method"] = payment.Method.ToString(),
                    ["status"] = invoice.Status.ToString(),
                }));

                await unitOfWork.SaveChangesAsync(txCt);
            }, ct);
        }
        catch (ConflictException)
        {
            // A concurrent request with the same key may have won the race; if so, answer as it did.
            if (await ReplayAsync(idempotencyKey!, requestHash, ct) is { } winner)
            {
                return winner;
            }

            throw;
        }

        return new RecordPaymentResult(PaymentResponse.From(payment), Replayed: false);
    }

    private async Task<RecordPaymentResult?> ReplayAsync(string key, string requestHash, CancellationToken ct)
    {
        var record = await idempotency.FindAsync(key, ct);
        if (record is null)
        {
            return null;
        }

        if (record.RequestHash != requestHash)
        {
            throw new IdempotencyKeyReusedException(key);
        }

        var payment = await payments.FindAsync(record.ResourceId, ct)
            ?? throw new InvalidOperationException($"Idempotency record {key} points to missing payment {record.ResourceId}.");
        return new RecordPaymentResult(PaymentResponse.From(payment), Replayed: true);
    }

    private void EnsurePayable(Invoice invoice, PaymentRequest request)
    {
        if (invoice.Status != InvoiceStatus.Issued)
        {
            throw new ConflictException(invoice.Status == InvoiceStatus.Paid
                ? $"Invoice {invoice.DocumentNumber} is already fully paid."
                : $"Invoice is {invoice.Status}; payments can only be recorded on issued invoices.");
        }

        var errors = new List<ValidationFailure>();
        if (request.Amount > invoice.Balance)
        {
            errors.Add(new(nameof(PaymentRequest.Amount), $"Amount exceeds the outstanding balance of {invoice.Balance.ToString("0.00", CultureInfo.InvariantCulture)}."));
        }

        if (request.PaidOn < invoice.IssueDate)
        {
            errors.Add(new(nameof(PaymentRequest.PaidOn), "Payment date cannot be before the invoice issue date."));
        }

        if (request.PaidOn > Invoice.IssueDateFor(clock.GetUtcNow()))
        {
            errors.Add(new(nameof(PaymentRequest.PaidOn), "Payment date cannot be in the future."));
        }

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }
    }

    private static string HashOf(Guid invoiceId, PaymentRequest r) => IdempotencyRecord.Hash(
        "RecordPayment",
        invoiceId.ToString(),
        r.Amount.ToString("0.00", CultureInfo.InvariantCulture),
        r.PaidOn.ToString("O", CultureInfo.InvariantCulture),
        ((int)r.Method).ToString(CultureInfo.InvariantCulture),
        string.IsNullOrWhiteSpace(r.Reference) ? null : r.Reference.Trim());
}
