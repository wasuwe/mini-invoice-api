using FluentAssertions;
using FluentValidation;
using MiniInvoice.Application.Common;
using MiniInvoice.Application.Customers;
using MiniInvoice.Application.Invoices;
using MiniInvoice.Application.Payments;
using MiniInvoice.Domain.Invoices;
using MiniInvoice.Domain.Payments;

namespace MiniInvoice.UnitTests.Application;

public class PaymentServiceTests
{
    private readonly FakeCustomers _customers = new();
    private readonly FakeProducts _products = new();
    private readonly FakeInvoices _invoices = new();
    private readonly FakePayments _payments = new();
    private readonly FakeIdempotencyStore _idempotency = new();
    private readonly FakeUnitOfWork _uow = new();
    private readonly FakeDocumentNumbers _numbers = new();
    private readonly FakeAuditLog _audit = new();

    private static DateOnly Today => Invoice.IssueDateFor(DateTimeOffset.UtcNow);

    private InvoiceService Invoices() => new(
        _invoices, _customers, _products, _uow, _numbers, _audit,
        new InvoiceRequestValidator(), new VoidInvoiceRequestValidator(), new PageQueryValidator(), TimeProvider.System);

    private PaymentService Payments() => new(
        _payments, _invoices, _idempotency, _numbers, _uow, _audit,
        new PaymentRequestValidator(), new PageQueryValidator(), TimeProvider.System);

    [Fact]
    public async Task Partial_then_final_payment_marks_invoice_paid_with_receipts()
    {
        var invoiceId = await IssuedInvoiceAsync(1000m); // amount due 1,070.00

        var first = await Payments().RecordAsync(invoiceId, "key-1", new(500m, Today, PaymentMethod.BankTransfer, "TRX-1"));
        var second = await Payments().RecordAsync(invoiceId, "key-2", new(570m, Today, PaymentMethod.Cash, null));

        first.Payment.ReceiptNumber.Should().MatchRegex(@"^RC-\d{6}-0001$");
        second.Payment.ReceiptNumber.Should().MatchRegex(@"^RC-\d{6}-0002$");
        var invoice = await Invoices().GetAsync(invoiceId);
        invoice.Status.Should().Be(InvoiceStatus.Paid);
        invoice.AmountPaid.Should().Be(1070m);
        invoice.Balance.Should().Be(0m);
        _audit.Entries.Select(e => e.Action).Should().Contain("PaymentRecorded");
    }

    [Fact]
    public async Task Same_key_and_same_request_replays_without_recording_again()
    {
        var invoiceId = await IssuedInvoiceAsync(1000m);
        var request = new PaymentRequest(100m, Today, PaymentMethod.Cash, null);

        var first = await Payments().RecordAsync(invoiceId, "retry-me", request);
        var retry = await Payments().RecordAsync(invoiceId, "retry-me", request);

        first.Replayed.Should().BeFalse();
        retry.Replayed.Should().BeTrue();
        retry.Payment.Should().Be(first.Payment);
        _payments.Items.Should().ContainSingle();
        (await Invoices().GetAsync(invoiceId)).AmountPaid.Should().Be(100m);
    }

    [Fact]
    public async Task Same_key_with_a_different_request_is_rejected()
    {
        var invoiceId = await IssuedInvoiceAsync(1000m);
        await Payments().RecordAsync(invoiceId, "k", new(100m, Today, PaymentMethod.Cash, null));

        var act = () => Payments().RecordAsync(invoiceId, "k", new(200m, Today, PaymentMethod.Cash, null));

        await act.Should().ThrowAsync<IdempotencyKeyReusedException>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("has space")]
    public async Task Missing_or_malformed_key_is_a_validation_error(string? key)
    {
        var invoiceId = await IssuedInvoiceAsync(1000m);

        var act = () => Payments().RecordAsync(invoiceId, key, new(100m, Today, PaymentMethod.Cash, null));

        (await act.Should().ThrowAsync<ValidationException>()).Which.Errors
            .Should().ContainSingle(e => e.PropertyName == PaymentService.IdempotencyKeyField);
    }

    [Fact]
    public async Task Overpayment_and_future_date_are_rejected()
    {
        var invoiceId = await IssuedInvoiceAsync(1000m);

        var act = () => Payments().RecordAsync(invoiceId, "k", new(1070.01m, Today.AddDays(1), PaymentMethod.Cash, null));

        (await act.Should().ThrowAsync<ValidationException>()).Which.Errors.Select(e => e.PropertyName)
            .Should().BeEquivalentTo("Amount", "PaidOn");
        _payments.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Draft_cannot_be_paid()
    {
        var invoiceId = await DraftAsync(1000m);

        var act = () => Payments().RecordAsync(invoiceId, "k", new(10m, Today, PaymentMethod.Cash, null));

        await act.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Void_keeps_the_number_and_blocks_payments()
    {
        var invoiceId = await IssuedInvoiceAsync(1000m);

        var voided = await Invoices().VoidAsync(invoiceId, new("Wrong customer"));

        voided.Status.Should().Be(InvoiceStatus.Void);
        voided.DocumentNumber.Should().NotBeNull();
        voided.VoidReason.Should().Be("Wrong customer");
        voided.Balance.Should().Be(0m, "a void invoice owes nothing");
        await Payments().Invoking(p => p.RecordAsync(invoiceId, "k", new(10m, Today, PaymentMethod.Cash, null)))
            .Should().ThrowAsync<ConflictException>();
        await Invoices().Invoking(s => s.VoidAsync(invoiceId, new("again"))).Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Invoice_with_payments_or_still_draft_cannot_be_voided()
    {
        var paidId = await IssuedInvoiceAsync(1000m);
        await Payments().RecordAsync(paidId, "k", new(10m, Today, PaymentMethod.Cash, null));
        var draftId = await DraftAsync(1000m);

        await Invoices().Invoking(s => s.VoidAsync(paidId, new("x"))).Should().ThrowAsync<ConflictException>().WithMessage("*has payments*");
        await Invoices().Invoking(s => s.VoidAsync(draftId, new("x"))).Should().ThrowAsync<ConflictException>().WithMessage("*delete the draft*");
    }

    [Fact]
    public async Task Audit_trail_records_each_step_in_order()
    {
        var invoiceId = await IssuedInvoiceAsync(1000m);
        await Invoices().VoidAsync(invoiceId, new("Duplicate"));

        var trail = await Invoices().AuditTrailAsync(invoiceId, new PageQuery());

        trail.Items.Select(e => e.Action).Should().Equal("DraftCreated", "Issued", "Voided");
        trail.Items[^1].Details["reason"].Should().Be("Duplicate");
        trail.Items[1].Details.Should().ContainKey("documentNumber");
    }

    private async Task<Guid> DraftAsync(decimal price)
    {
        var customer = await new CustomerService(_customers, _invoices, _uow, new CustomerRequestValidator(), new PageQueryValidator(), TimeProvider.System)
            .CreateAsync(new("Acme", "0105536000313", "0000" + _customers.Items.Count, null, null, null));
        var draft = await Invoices().CreateDraftAsync(new InvoiceRequest(
            customer.Id, VatMode.Exclusive, 0m, null, null, [new InvoiceLineRequest(null, "Fee", "job", 1, price)]));
        return draft.Id;
    }

    private async Task<Guid> IssuedInvoiceAsync(decimal price)
    {
        var id = await DraftAsync(price);
        await Invoices().IssueAsync(id);
        return id;
    }
}
