using System.Text;
using FluentAssertions;
using FluentValidation;
using MiniInvoice.Application.Common;
using MiniInvoice.Application.CreditNotes;
using MiniInvoice.Application.Reports;
using MiniInvoice.Domain.CreditNotes;
using MiniInvoice.Domain.Invoices;

namespace MiniInvoice.UnitTests.Application;

public class SalesTaxReportTests
{
    private static readonly DateTimeOffset Nov = new(2026, 11, 10, 3, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Dec = new(2026, 12, 2, 3, 0, 0, TimeSpan.Zero);

    private readonly FakeInvoices _invoices = new();
    private readonly FakeCreditNotes _creditNotes = new();

    private SalesTaxReportService Service() => new(_invoices, _creditNotes);

    private Invoice Issued(string number, decimal price, DateTimeOffset at, string customer = "Acme, Ltd.")
    {
        var buyer = new CustomerSnapshot(Guid.NewGuid(), customer, "0105536000313", "00000", null);
        var invoice = Invoice.CreateDraft(buyer, VatMode.Exclusive, 0m, null, null, [new(null, "Item", "ea", 1, price, 0)], at);
        invoice.Issue(number, at);
        _invoices.Add(invoice);
        return invoice;
    }

    [Fact]
    public async Task Month_has_its_invoices_void_ones_at_zero_and_credit_notes_negative()
    {
        var a = Issued("INV-202611-0001", 1000m, Nov);
        var b = Issued("INV-202611-0002", 500m, Nov);
        b.Void("wrong customer", Nov);
        Issued("INV-202612-0001", 9999m, Dec); // other month
        _creditNotes.Items.Add(new CreditNote(a, "CN-202611-0001", 107m, "return", Nov));

        var report = await Service().BuildAsync("202611");

        report.Rows.Select(r => r.DocumentNumber).Should().Equal("CN-202611-0001", "INV-202611-0001", "INV-202611-0002");
        report.Rows.Single(r => r.DocumentNumber == "INV-202611-0002").Should().Match<SalesTaxRow>(r => r.Void && r.VatAmount == 0);
        var cn = report.Rows.Single(r => r.DocumentType == SalesTaxReportService.CreditNoteType);
        cn.VatableAmount.Should().Be(-100m);
        cn.VatAmount.Should().Be(-7m);
        cn.Reference.Should().Be("INV-202611-0001");
        report.TotalVatableAmount.Should().Be(900m);
        report.TotalVatAmount.Should().Be(63m);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("2026-11")]
    [InlineData("202613")]
    [InlineData("20261")]
    public async Task Period_must_be_a_valid_yyyyMM(string? period)
    {
        await Service().Invoking(s => s.BuildAsync(period)).Should().ThrowAsync<ValidationException>();
    }

    [Fact]
    public async Task Csv_has_bom_thai_headers_quotes_and_neutralized_formulas()
    {
        Issued("INV-202611-0001", 1000m, Nov, customer: "=HYPERLINK(\"x\"), Co.");

        var csv = SalesTaxReportService.ToCsv(await Service().BuildAsync("202611"));

        csv.Take(3).Should().Equal(Encoding.UTF8.GetPreamble());
        var text = Encoding.UTF8.GetString(csv, 3, csv.Length - 3);
        text.Should().StartWith("วันที่,เลขที่เอกสาร");
        text.Should().Contain("\"'=HYPERLINK(\"\"x\"\"), Co.\"");
        text.Should().Contain("1000.00,70.00");
    }

    private sealed class FakeCreditNotes : ICreditNoteRepository
    {
        public List<CreditNote> Items { get; } = [];

        public Task<PagedResult<CreditNote>> ListForInvoiceAsync(Guid invoiceId, PageQuery query, CancellationToken cancellationToken = default) =>
            Task.FromResult(new PagedResult<CreditNote>(Items.Where(c => c.InvoiceId == invoiceId).ToList(), 1, 100, Items.Count));

        public Task<IReadOnlyList<CreditNote>> ListIssuedBetweenAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CreditNote>>(Items.Where(c => c.IssueDate >= from && c.IssueDate <= to).ToList());

        public void Add(CreditNote creditNote) => Items.Add(creditNote);
    }
}
