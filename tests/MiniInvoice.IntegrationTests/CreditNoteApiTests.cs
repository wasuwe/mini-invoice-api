using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using MiniInvoice.Domain.Documents;
using MiniInvoice.IntegrationTests.Infrastructure;

namespace MiniInvoice.IntegrationTests;

[Collection(ApiCollection.Name)]
public class CreditNoteApiTests(ApiFactory factory)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Credit_notes_get_cn_numbers_and_reduce_the_balance()
    {
        var invoiceId = await IssuedInvoiceAsync(1000m); // total 1,070.00

        var first = await _client.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/credit-notes", new { amount = 107m, reason = "คืนสินค้า 1 ชิ้น" });
        first.StatusCode.Should().Be(HttpStatusCode.Created, await first.Content.ReadAsStringAsync());
        var note = await first.Content.ReadFromJsonAsync<CreditNoteDto>(Json);
        note!.DocumentNumber.Should().MatchRegex($@"^CN-{DocumentNumbers.PeriodOf(DateTimeOffset.UtcNow)}-\d{{4}}$");
        note.VatAmount.Should().Be(7m);
        note.NetAmount.Should().Be(100m);

        var invoice = await _client.GetFromJsonAsync<InvoiceDto>($"/api/v1/invoices/{invoiceId}", Json);
        invoice!.CreditedAmount.Should().Be(107m);
        invoice.Balance.Should().Be(963m);

        // Crediting the rest settles the invoice.
        (await _client.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/credit-notes", new { amount = 963m, reason = "ยกเลิกบริการ" }))
            .StatusCode.Should().Be(HttpStatusCode.Created);
        (await _client.GetFromJsonAsync<InvoiceDto>($"/api/v1/invoices/{invoiceId}", Json))!.Status.Should().Be("Paid");

        var list = await _client.GetFromJsonAsync<PageDto>($"/api/v1/invoices/{invoiceId}/credit-notes", Json);
        list!.TotalCount.Should().Be(2);
    }

    [Fact]
    public async Task Over_crediting_is_rejected_and_credited_invoices_cannot_be_voided()
    {
        var invoiceId = await IssuedInvoiceAsync(1000m);

        var tooMuch = await _client.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/credit-notes", new { amount = 1070.01m, reason = "x" });
        tooMuch.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await _client.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/credit-notes", new { amount = 10m, reason = "ส่วนลด" }))
            .StatusCode.Should().Be(HttpStatusCode.Created);
        var voidResponse = await _client.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/void", new { reason = "x" });
        voidResponse.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Draft_cannot_be_credited()
    {
        var draftId = await DraftAsync(100m);

        var response = await _client.PostAsJsonAsync($"/api/v1/invoices/{draftId}/credit-notes", new { amount = 1m, reason = "x" });

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Concurrent_credit_notes_never_exceed_the_total()
    {
        var invoiceId = await IssuedInvoiceAsync(1000m); // 1,070.00

        // Six notes of 300 would credit 1,800; only three fit.
        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ =>
            _client.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/credit-notes", new { amount = 300m, reason = "race" })));

        var created = responses.Count(r => r.StatusCode == HttpStatusCode.Created);
        created.Should().BeInRange(1, 3);
        var invoice = await _client.GetFromJsonAsync<InvoiceDto>($"/api/v1/invoices/{invoiceId}", Json);
        invoice!.CreditedAmount.Should().Be(300m * created).And.BeLessThanOrEqualTo(1070m);
    }

    private async Task<Guid> DraftAsync(decimal price)
    {
        var digits = Enumerable.Range(0, 12).Select(_ => Random.Shared.Next(10)).ToArray();
        var taxId = string.Concat(digits) + (11 - digits.Select((d, i) => d * (13 - i)).Sum() % 11) % 10;
        var customer = await _client.PostAsJsonAsync("/api/v1/customers", new { name = "Credit note test", taxId });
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
        return (await draft.Content.ReadFromJsonAsync<IdDto>())!.Id;
    }

    private async Task<Guid> IssuedInvoiceAsync(decimal price)
    {
        var id = await DraftAsync(price);
        (await _client.PostAsync($"/api/v1/invoices/{id}/issue", null)).EnsureSuccessStatusCode();
        return id;
    }

    private sealed record IdDto(Guid Id);

    private sealed record CreditNoteDto(Guid Id, string DocumentNumber, decimal Amount, decimal NetAmount, decimal VatAmount);

    private sealed record InvoiceDto(Guid Id, string Status, decimal CreditedAmount, decimal Balance);

    private sealed record PageDto(int TotalCount);
}
