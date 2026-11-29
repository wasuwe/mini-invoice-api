using FluentValidation;
using MiniInvoice.Domain.Payments;

namespace MiniInvoice.Application.Payments;

public sealed record PaymentRequest(decimal Amount, DateOnly PaidOn, PaymentMethod Method, string? Reference);

public sealed record PaymentResponse(
    Guid Id,
    Guid InvoiceId,
    string ReceiptNumber,
    decimal Amount,
    DateOnly PaidOn,
    PaymentMethod Method,
    string? Reference,
    DateTimeOffset CreatedAt)
{
    public static PaymentResponse From(Payment p) =>
        new(p.Id, p.InvoiceId, p.ReceiptNumber, p.Amount, p.PaidOn, p.Method, p.Reference, p.CreatedAt);
}

/// <summary>Result of recording a payment; <see cref="Replayed"/> is true when an earlier result was returned for the same key.</summary>
public sealed record RecordPaymentResult(PaymentResponse Payment, bool Replayed);

public sealed class PaymentRequestValidator : AbstractValidator<PaymentRequest>
{
    public PaymentRequestValidator()
    {
        RuleFor(r => r.Amount).GreaterThan(0).PrecisionScale(18, 2, ignoreTrailingZeros: true);
        RuleFor(r => r.PaidOn).NotEmpty();
        RuleFor(r => r.Method).IsInEnum();
        RuleFor(r => r.Reference).MaximumLength(Payment.ReferenceMaxLength);
    }
}
