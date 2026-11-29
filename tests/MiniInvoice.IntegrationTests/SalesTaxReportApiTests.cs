using System.Net;
using System.Net.Http.Json;
using System.Text;
using FluentAssertions;
using MiniInvoice.Domain.Documents;
using MiniInvoice.IntegrationTests.Infrastructure;

namespace MiniInvoice.IntegrationTests;

[Collection(ApiCollection.Name)]
public class SalesTaxReportApiTests(ApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Report_lists_this_months_documents_with_consistent_totals()
    {
        var (invoiceId, number) = await IssuedInvoiceAsync(1000m);
        var cn = await _client.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/credit-notes", new { amount = 107m, reason = "return" });
        cn.EnsureSuccessStatusCode();
        var cnNumber = (await cn.Content.ReadFromJsonAsync<NumberDto>())!.DocumentNumber;
        var (voidId, voidNumber) = await IssuedInvoiceAsync(500m);
        (await _client.PostAsJsonAsync($"/api/v1/invoices/{voidId}/void", new { reason = "x" })).EnsureSuccessStatusCode();

        var period = DocumentNumbers.PeriodOf(DateTimeOffset.UtcNow);
        var report = await _client.GetFromJsonAsync<ReportDto>($"/api/v1/reports/sales-tax?period={period}");

        report!.Rows.Should().ContainSingle(r => r.DocumentNumber == number).Which.VatAmount.Should().Be(70m);
        report.Rows.Should().ContainSingle(r => r.DocumentNumber == cnNumber).Which.VatAmount.Should().Be(-7m);
        report.Rows.Should().ContainSingle(r => r.DocumentNumber == voidNumber).Which.Should().Match<RowDto>(r => r.Void && r.VatAmount == 0);
        report.TotalVatAmount.Should().Be(report.Rows.Sum(r => r.VatAmount));
        report.TotalVatableAmount.Should().Be(report.Rows.Sum(r => r.VatableAmount));
    }

    [Fact]
    public async Task Csv_download_is_utf8_with_bom()
    {
        await IssuedInvoiceAsync(100m);
        var period = DocumentNumbers.PeriodOf(DateTimeOffset.UtcNow);

        var response = await _client.GetAsync($"/api/v1/reports/sales-tax?period={period}&format=csv");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/csv");
        response.Content.Headers.ContentDisposition!.FileName!.Trim('"').Should().Be($"sales-tax-{period}.csv");
        var bytes = await response.Content.ReadAsByteArrayAsync();
        bytes.Take(3).Should().Equal(Encoding.UTF8.GetPreamble());
        Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3).Should().StartWith("วันที่,");
    }

    [Fact]
    public async Task Invalid_period_returns_400()
    {
        var response = await _client.GetAsync("/api/v1/reports/sales-tax?period=2026-11");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private async Task<(Guid Id, string Number)> IssuedInvoiceAsync(decimal price)
    {
        var digits = Enumerable.Range(0, 12).Select(_ => Random.Shared.Next(10)).ToArray();
        var taxId = string.Concat(digits) + (11 - digits.Select((d, i) => d * (13 - i)).Sum() % 11) % 10;
        var customer = await _client.PostAsJsonAsync("/api/v1/customers", new { name = "Report test", taxId });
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
        var id = (await draft.Content.ReadFromJsonAsync<IdDto>())!.Id;
        var issued = await _client.PostAsync($"/api/v1/invoices/{id}/issue", null);
        issued.EnsureSuccessStatusCode();
        return (id, (await issued.Content.ReadFromJsonAsync<NumberDto>())!.DocumentNumber);
    }

    private sealed record IdDto(Guid Id);

    private sealed record NumberDto(Guid Id, string DocumentNumber);

    private sealed record RowDto(string DocumentNumber, string DocumentType, decimal VatableAmount, decimal VatAmount, bool Void);

    private sealed record ReportDto(string Period, IReadOnlyList<RowDto> Rows, decimal TotalVatableAmount, decimal TotalVatAmount);
}
