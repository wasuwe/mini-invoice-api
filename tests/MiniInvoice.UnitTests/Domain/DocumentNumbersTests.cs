using System.Globalization;
using FluentAssertions;
using MiniInvoice.Domain.Documents;
using MiniInvoice.Domain.Invoices;

namespace MiniInvoice.UnitTests.Domain;

public class DocumentNumbersTests
{
    [Theory]
    [InlineData("2026-11-30T16:59:59Z", "202611")] // 23:59:59 in Bangkok
    [InlineData("2026-11-30T17:00:00Z", "202612")] // 00:00 on 1 Dec in Bangkok
    [InlineData("2026-12-31T17:00:00Z", "202701")]
    public void Period_follows_thai_local_month(string utc, string expected)
    {
        DocumentNumbers.PeriodOf(DateTimeOffset.Parse(utc, CultureInfo.InvariantCulture)).Should().Be(expected);
    }

    [Fact]
    public void Period_uses_gregorian_year_even_under_thai_culture()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("th-TH");
            DocumentNumbers.PeriodOf(new DateTimeOffset(2026, 11, 29, 3, 0, 0, TimeSpan.Zero)).Should().Be("202611");
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Theory]
    [InlineData(DocumentType.Invoice, 1, "INV-202611-0001")]
    [InlineData(DocumentType.Invoice, 42, "INV-202611-0042")]
    [InlineData(DocumentType.Receipt, 9999, "RC-202611-9999")]
    [InlineData(DocumentType.Invoice, 12345, "INV-202611-12345")]
    public void Formats_prefix_period_and_padded_number(DocumentType type, int number, string expected)
    {
        DocumentNumbers.Format(type, "202611", number).Should().Be(expected);
    }

    [Fact]
    public void Issue_sets_number_and_thai_issue_date_and_blocks_further_edits()
    {
        var buyer = new CustomerSnapshot(Guid.NewGuid(), "Acme", "0105536000313", "00000", null);
        var line = new InvoiceLineDraft(null, "Item", "ea", 1, 100m, 0);
        var created = new DateTimeOffset(2026, 11, 30, 10, 0, 0, TimeSpan.Zero);
        var invoice = Invoice.CreateDraft(buyer, VatMode.Exclusive, 0m, null, null, [line], created);

        var issuedAt = new DateTimeOffset(2026, 11, 30, 18, 0, 0, TimeSpan.Zero); // 1 Dec 01:00 Bangkok
        invoice.Issue("INV-202612-0001", issuedAt);

        invoice.Status.Should().Be(InvoiceStatus.Issued);
        invoice.DocumentNumber.Should().Be("INV-202612-0001");
        invoice.IssueDate.Should().Be(new DateOnly(2026, 12, 1));
        invoice.IssuedAt.Should().Be(issuedAt);

        var edit = () => invoice.UpdateDraft(buyer, VatMode.Exclusive, 0m, null, null, [line], issuedAt);
        var reissue = () => invoice.Issue("INV-202612-0002", issuedAt);
        edit.Should().Throw<InvalidOperationException>();
        reissue.Should().Throw<InvalidOperationException>();
    }
}
