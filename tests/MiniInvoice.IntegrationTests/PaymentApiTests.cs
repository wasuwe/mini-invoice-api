using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniInvoice.Domain.Documents;
using MiniInvoice.Infrastructure.Persistence;
using MiniInvoice.IntegrationTests.Infrastructure;

namespace MiniInvoice.IntegrationTests;

[Collection(ApiCollection.Name)]
public class PaymentApiTests(ApiFactory factory)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly HttpClient _client = factory.CreateClient();

    private static string Today => DateOnly.FromDateTime(DocumentNumbers.ToThaiTime(DateTimeOffset.UtcNow).DateTime)
        .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); // th-TH would give the Buddhist year

    [Fact]
    public async Task Payments_settle_the_invoice_and_each_gets_a_receipt_number()
    {
        var invoiceId = await IssuedInvoiceAsync(1000m); // amount due 1,070.00

        var first = await PayAsync(invoiceId, NewKey(), 400m);
        var second = await PayAsync(invoiceId, NewKey(), 670m);

        first.StatusCode.Should().Be(HttpStatusCode.Created, await first.Content.ReadAsStringAsync());
        second.StatusCode.Should().Be(HttpStatusCode.Created);
        var receipt = await first.Content.ReadFromJsonAsync<PaymentDto>(Json);
        receipt!.ReceiptNumber.Should().MatchRegex($@"^RC-{DocumentNumbers.PeriodOf(DateTimeOffset.UtcNow)}-\d{{4,}}$");
        first.Headers.Location!.AbsolutePath.Should().Be($"/api/v1/invoices/{invoiceId}/payments/{receipt.Id}");

        var invoice = await _client.GetFromJsonAsync<InvoiceDto>($"/api/v1/invoices/{invoiceId}", Json);
        invoice!.Status.Should().Be("Paid");
        invoice.AmountPaid.Should().Be(1070m);
        invoice.Balance.Should().Be(0m);

        var list = await _client.GetFromJsonAsync<PageDto<PaymentDto>>($"/api/v1/invoices/{invoiceId}/payments", Json);
        list!.TotalCount.Should().Be(2);

        (await PayAsync(invoiceId, NewKey(), 1m)).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Retry_with_the_same_key_returns_the_original_payment()
    {
        var invoiceId = await IssuedInvoiceAsync(1000m);
        var key = NewKey();

        var first = await PayAsync(invoiceId, key, 100m);
        var retry = await PayAsync(invoiceId, key, 100m);

        retry.StatusCode.Should().Be(HttpStatusCode.Created);
        retry.Headers.GetValues("Idempotent-Replayed").Should().Equal("true");
        first.Headers.Contains("Idempotent-Replayed").Should().BeFalse();
        (await retry.Content.ReadFromJsonAsync<PaymentDto>(Json)).Should().Be(await first.Content.ReadFromJsonAsync<PaymentDto>(Json));
        (await _client.GetFromJsonAsync<InvoiceDto>($"/api/v1/invoices/{invoiceId}", Json))!.AmountPaid.Should().Be(100m);
    }

    [Fact]
    public async Task Concurrent_requests_with_the_same_key_record_one_payment()
    {
        var invoiceId = await IssuedInvoiceAsync(1000m);
        var key = NewKey();

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => PayAsync(invoiceId, key, 100m)));

        responses.Should().OnlyContain(r => r.StatusCode == HttpStatusCode.Created);
        var ids = await Task.WhenAll(responses.Select(async r => (await r.Content.ReadFromJsonAsync<PaymentDto>(Json))!.Id));
        ids.Distinct().Should().ContainSingle();

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.Payments.CountAsync(p => p.InvoiceId == invoiceId)).Should().Be(1);
        (await db.Invoices.SingleAsync(i => i.Id == invoiceId)).AmountPaid.Should().Be(100m);
    }

    [Fact]
    public async Task Concurrent_different_payments_cannot_overpay()
    {
        var invoiceId = await IssuedInvoiceAsync(1000m); // 1,070.00 due

        // Each alone fits the balance; together they would pay 1,500.
        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => PayAsync(invoiceId, NewKey(), 300m)));

        var succeeded = responses.Count(r => r.StatusCode == HttpStatusCode.Created);
        responses.Should().OnlyContain(r => r.StatusCode == HttpStatusCode.Created
            || r.StatusCode == HttpStatusCode.Conflict
            || r.StatusCode == HttpStatusCode.BadRequest);
        succeeded.Should().BeInRange(1, 3);

        var invoice = await _client.GetFromJsonAsync<InvoiceDto>($"/api/v1/invoices/{invoiceId}", Json);
        invoice!.AmountPaid.Should().Be(300m * succeeded).And.BeLessThanOrEqualTo(1070m);
    }

    [Fact]
    public async Task Key_reused_for_a_different_request_returns_422()
    {
        var invoiceId = await IssuedInvoiceAsync(1000m);
        var key = NewKey();
        await PayAsync(invoiceId, key, 100m);

        var response = await PayAsync(invoiceId, key, 200m);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
    }

    [Fact]
    public async Task Missing_key_returns_400()
    {
        var invoiceId = await IssuedInvoiceAsync(1000m);

        var response = await _client.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/payments",
            new { amount = 10m, paidOn = Today, method = "Cash" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<ValidationProblemDetails>())!.Errors.Keys.Should().Contain("Idempotency-Key");
    }

    [Fact]
    public async Task Void_keeps_number_and_audit_trail_comes_from_mongodb()
    {
        var invoiceId = await IssuedInvoiceAsync(500m);

        var voided = await _client.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/void", new { reason = "Issued to the wrong customer" });

        voided.StatusCode.Should().Be(HttpStatusCode.OK);
        var invoice = await voided.Content.ReadFromJsonAsync<InvoiceDto>(Json);
        invoice!.Status.Should().Be("Void");
        invoice.DocumentNumber.Should().NotBeNull();
        (await PayAsync(invoiceId, NewKey(), 1m)).StatusCode.Should().Be(HttpStatusCode.Conflict);

        var audit = await _client.GetFromJsonAsync<PageDto<AuditDto>>($"/api/v1/invoices/{invoiceId}/audit", Json);
        audit!.Items.Select(a => a.Action).Should().Equal("DraftCreated", "Issued", "Voided");
        audit.Items[^1].Details["reason"].Should().Be("Issued to the wrong customer");
        audit.Items[1].Details["documentNumber"].Should().Be(invoice.DocumentNumber);
    }

    [Fact]
    public async Task Paid_invoice_cannot_be_voided()
    {
        var invoiceId = await IssuedInvoiceAsync(500m);
        await PayAsync(invoiceId, NewKey(), 10m);

        var response = await _client.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/void", new { reason = "x" });

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    private static string NewKey() => Guid.NewGuid().ToString();

    private Task<HttpResponseMessage> PayAsync(Guid invoiceId, string key, decimal amount)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/invoices/{invoiceId}/payments")
        {
            Content = JsonContent.Create(new { amount, paidOn = Today, method = "BankTransfer", reference = "TRX" }),
        };
        request.Headers.Add("Idempotency-Key", key);
        return _client.SendAsync(request);
    }

    private async Task<Guid> IssuedInvoiceAsync(decimal price)
    {
        var customer = await _client.PostAsJsonAsync("/api/v1/customers", new { name = "Payment test", taxId = RandomTaxId() });
        customer.EnsureSuccessStatusCode();
        var customerId = (await customer.Content.ReadFromJsonAsync<IdDto>())!.Id;

        var draft = await _client.PostAsJsonAsync("/api/v1/invoices", new
        {
            customerId,
            vatMode = "Exclusive",
            withholdingTaxRate = 0,
            lines = new object[] { new { description = "Service", unit = "job", quantity = 1, unitPrice = price } },
        });
        draft.EnsureSuccessStatusCode();
        var invoiceId = (await draft.Content.ReadFromJsonAsync<IdDto>())!.Id;

        (await _client.PostAsync($"/api/v1/invoices/{invoiceId}/issue", null)).EnsureSuccessStatusCode();
        return invoiceId;
    }

    private static string RandomTaxId()
    {
        var digits = Enumerable.Range(0, 12).Select(_ => Random.Shared.Next(10)).ToArray();
        var sum = digits.Select((d, i) => d * (13 - i)).Sum();
        return string.Concat(digits) + (11 - sum % 11) % 10;
    }

    private sealed record IdDto(Guid Id);

    private sealed record PaymentDto(Guid Id, Guid InvoiceId, string ReceiptNumber, decimal Amount, DateOnly PaidOn, string Method, string? Reference, DateTimeOffset CreatedAt);

    private sealed record InvoiceDto(Guid Id, string Status, string? DocumentNumber, decimal AmountDue, decimal AmountPaid, decimal Balance);

    private sealed record AuditDto(string Action, DateTimeOffset At, Dictionary<string, string> Details);

    private sealed record PageDto<T>(IReadOnlyList<T> Items, int TotalCount);
}
