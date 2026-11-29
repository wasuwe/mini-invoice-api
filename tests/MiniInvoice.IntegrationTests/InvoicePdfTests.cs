using System.Net;
using System.Net.Http.Json;
using System.Text;
using FluentAssertions;
using MiniInvoice.IntegrationTests.Infrastructure;

namespace MiniInvoice.IntegrationTests;

/// <summary>
/// The PDF endpoint on the real stack. CI runs this on Linux, which also proves QuestPDF's native
/// rendering and the embedded Thai font work outside Windows.
/// </summary>
[Collection(ApiCollection.Name)]
public class InvoicePdfTests(ApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Issued_invoice_renders_a_pdf_named_after_its_number()
    {
        var invoiceId = await CreateDraftAsync();
        var issued = await (await _client.PostAsync($"/api/v1/invoices/{invoiceId}/issue", null))
            .Content.ReadFromJsonAsync<NumberDto>();

        var response = await _client.GetAsync($"/api/v1/invoices/{invoiceId}/pdf");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        response.Content.Headers.ContentDisposition!.DispositionType.Should().Be("inline");
        response.Content.Headers.ContentDisposition.FileName!.Trim('"').Should().Be($"{issued!.DocumentNumber}.pdf");

        var bytes = await response.Content.ReadAsByteArrayAsync();
        Encoding.ASCII.GetString(bytes, 0, 5).Should().Be("%PDF-");
        Encoding.ASCII.GetString(bytes).Should().Contain("Sarabun", "the embedded Thai font must be in the file");
        bytes.Length.Should().BeInRange(10_000, 4_000_000, "must stay under Vercel's 4.5 MB response limit");
    }

    [Fact]
    public async Task Draft_renders_with_a_draft_file_name()
    {
        var invoiceId = await CreateDraftAsync();

        var response = await _client.GetAsync($"/api/v1/invoices/{invoiceId}/pdf");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentDisposition!.FileName!.Trim('"').Should().StartWith("draft-");
    }

    [Fact]
    public async Task Unknown_invoice_returns_404_problem_details()
    {
        var response = await _client.GetAsync($"/api/v1/invoices/{Guid.NewGuid()}/pdf");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
    }

    private async Task<Guid> CreateDraftAsync()
    {
        var digits = Enumerable.Range(0, 12).Select(_ => Random.Shared.Next(10)).ToArray();
        var taxId = string.Concat(digits) + (11 - digits.Select((d, i) => d * (13 - i)).Sum() % 11) % 10;
        var customer = await _client.PostAsJsonAsync("/api/v1/customers", new { name = "บริษัท ทดสอบพีดีเอฟ จำกัด", taxId });
        customer.EnsureSuccessStatusCode();
        var customerId = (await customer.Content.ReadFromJsonAsync<IdDto>())!.Id;

        var draft = await _client.PostAsJsonAsync("/api/v1/invoices", new
        {
            customerId,
            vatMode = "Exclusive",
            withholdingTaxRate = 3,
            lines = new object[] { new { description = "ค่าที่ปรึกษา", unit = "ชั่วโมง", quantity = 4, unitPrice = 2500m } },
        });
        draft.EnsureSuccessStatusCode();
        return (await draft.Content.ReadFromJsonAsync<IdDto>())!.Id;
    }

    private sealed record IdDto(Guid Id);

    private sealed record NumberDto(Guid Id, string? DocumentNumber);
}
