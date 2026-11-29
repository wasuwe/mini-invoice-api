using FluentAssertions;
using MiniInvoice.Domain.Invoices;

namespace MiniInvoice.UnitTests.Domain;

public class InvoiceMathTests
{
    [Theory]
    [InlineData("0.5", "0.05", "0.03")]   // 0.025 -> away from zero
    [InlineData("3", "33.33", "99.99")]
    [InlineData("1.5", "10.01", "15.02")] // 15.015 -> 15.02 (banker's rounding would give 15.02 too)
    [InlineData("2.5", "0.01", "0.03")]   // 0.025 -> 0.03, banker's would give 0.02
    public void Line_gross_rounds_half_away_from_zero(string qty, string price, string expected)
    {
        InvoiceMath.LineGross(decimal.Parse(qty), decimal.Parse(price)).Should().Be(decimal.Parse(expected));
    }

    [Fact]
    public void Exclusive_vat_is_added_on_top()
    {
        var totals = InvoiceMath.Totals([300.00m, 199.99m], VatMode.Exclusive, 7m, 3m);

        totals.Should().Be(new InvoiceTotals(
            Subtotal: 499.99m,
            VatableAmount: 499.99m,
            VatAmount: 35.00m,          // 34.9993
            Total: 534.99m,
            WithholdingTaxAmount: 15.00m, // 3% of 499.99 = 14.9997
            AmountDue: 519.99m));
    }

    [Fact]
    public void Inclusive_vat_is_extracted_from_the_total()
    {
        var totals = InvoiceMath.Totals([1000m], VatMode.Inclusive, 7m, 0m);

        totals.VatAmount.Should().Be(65.42m); // 1000 × 7/107 = 65.4205...
        totals.VatableAmount.Should().Be(934.58m);
        totals.Total.Should().Be(1000m);
        totals.AmountDue.Should().Be(1000m);
    }

    [Fact]
    public void Withholding_tax_is_on_the_pre_vat_amount_for_inclusive_prices()
    {
        var totals = InvoiceMath.Totals([107m], VatMode.Inclusive, 7m, 3m);

        totals.VatableAmount.Should().Be(100m);
        totals.WithholdingTaxAmount.Should().Be(3m);
        totals.AmountDue.Should().Be(104m);
    }

    [Fact]
    public void Vatable_plus_vat_always_equals_total()
    {
        var random = new Random(42);
        for (var i = 0; i < 1000; i++)
        {
            var amount = Math.Round((decimal)random.NextDouble() * 100_000m, 2);
            foreach (var mode in new[] { VatMode.Exclusive, VatMode.Inclusive })
            {
                var t = InvoiceMath.Totals([amount], mode, 7m, 3m);
                (t.VatableAmount + t.VatAmount).Should().Be(t.Total);
                (t.Total - t.WithholdingTaxAmount).Should().Be(t.AmountDue);
            }
        }
    }
}

public class InvoiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 3, 0, 0, TimeSpan.Zero);
    private static readonly CustomerSnapshot Buyer = new(Guid.NewGuid(), "Acme", "0105536000313", "00000", null);

    private static InvoiceLineDraft Line(decimal qty = 1, decimal price = 100m, decimal discount = 0) =>
        new(null, "Item", "ea", qty, price, discount);

    [Fact]
    public void New_draft_has_numbered_lines_and_no_document_number()
    {
        var invoice = Invoice.CreateDraft(Buyer, VatMode.Exclusive, 0m, null, " ", [Line(), Line(2)], Now);

        invoice.Status.Should().Be(InvoiceStatus.Draft);
        invoice.DocumentNumber.Should().BeNull();
        invoice.Notes.Should().BeNull();
        invoice.VatRate.Should().Be(7m);
        invoice.Lines.Select(l => l.LineNumber).Should().Equal(1, 2);
        invoice.Lines.Should().OnlyContain(l => l.InvoiceId == invoice.Id);
        invoice.Total.Should().Be(321m);
    }

    [Fact]
    public void Draft_needs_at_least_one_line()
    {
        var act = () => Invoice.CreateDraft(Buyer, VatMode.Exclusive, 0m, null, null, [], Now);

        act.Should().Throw<ArgumentException>().WithParameterName("lines");
    }

    [Fact]
    public void Discount_cannot_exceed_line_value()
    {
        var act = () => Invoice.CreateDraft(Buyer, VatMode.Exclusive, 0m, null, null, [Line(1, 100m, 100.01m)], Now);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(4)]
    [InlineData(7)]
    public void Unsupported_withholding_rate_is_rejected(decimal rate)
    {
        var act = () => Invoice.CreateDraft(Buyer, VatMode.Exclusive, rate, null, null, [Line()], Now);

        act.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("withholdingTaxRate");
    }

    [Fact]
    public void Update_replaces_all_lines()
    {
        var invoice = Invoice.CreateDraft(Buyer, VatMode.Exclusive, 0m, null, null, [Line(), Line(), Line()], Now);

        invoice.UpdateDraft(Buyer, VatMode.Exclusive, 0m, null, null, [Line(5)], Now.AddMinutes(1));

        invoice.Lines.Should().ContainSingle().Which.Quantity.Should().Be(5);
        invoice.Subtotal.Should().Be(500m);
        invoice.UpdatedAt.Should().Be(Now.AddMinutes(1));
    }
}
