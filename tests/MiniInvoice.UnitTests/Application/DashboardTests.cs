using FluentAssertions;
using MiniInvoice.Application.Reports;
using MiniInvoice.Domain.CreditNotes;
using MiniInvoice.Domain.Customers;
using MiniInvoice.Domain.Invoices;
using MiniInvoice.Domain.Payments;

namespace MiniInvoice.UnitTests.Application;

public class DashboardTests
{
    // 15 Dec 2026, 10:00 Bangkok.
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 3, 0, 0, TimeSpan.Zero);

    private readonly FakeInvoices _invoices = new();
    private readonly FakePayments _payments = new();
    private readonly FakeCustomers _customers = new();
    private readonly FakeCreditNotes _creditNotes = new();

    private DashboardService Service() => new(_invoices, _payments, _creditNotes, _customers, new FixedClock(Now));

    private Invoice Issued(Customer customer, decimal price, DateTimeOffset issuedAt, DateOnly? due, string number)
    {
        var invoice = Invoice.CreateDraft(CustomerSnapshot.From(customer), VatMode.Exclusive, 0m, due, null,
            [new(null, "Item", "ea", 1, price, 0)], issuedAt);
        invoice.Issue(number, issuedAt);
        _invoices.Add(invoice);
        return invoice;
    }

    [Fact]
    public async Task Aging_puts_open_balances_in_the_right_overdue_bucket()
    {
        var acme = new Customer("Acme", "0105536000313", "00000", null, null, null, Now);
        var oct = new DateTimeOffset(2026, 10, 1, 3, 0, 0, TimeSpan.Zero);
        Issued(acme, 100m, Now, new DateOnly(2026, 12, 31), "INV-202612-0001");   // not due yet: 107
        Issued(acme, 200m, oct, new DateOnly(2026, 12, 5), "INV-202610-0001");    // 10 days over: 214
        Issued(acme, 300m, oct, new DateOnly(2026, 10, 10), "INV-202610-0002");   // 66 days over: 321
        var paid = Issued(acme, 400m, oct, new DateOnly(2026, 10, 1), "INV-202610-0003");
        paid.ApplyPayment(paid.AmountDue, Now);                                    // settled: not open
        _invoices.Add(Invoice.CreateDraft(CustomerSnapshot.From(acme), VatMode.Exclusive, 0m, null, null, [new(null, "x", "ea", 1, 1m, 0)], Now));

        var d = await Service().BuildAsync();

        d.Aging.Single(b => b.Key == "current").Amount.Should().Be(107m);
        d.Aging.Single(b => b.Key == "1-30").Amount.Should().Be(214m);
        d.Aging.Single(b => b.Key == "61-90").Amount.Should().Be(321m);
        d.Aging.Sum(b => b.Amount).Should().Be(d.Outstanding.Amount);
        d.Outstanding.Should().Be(new MoneyCount(642m, 3));
        d.Overdue.Should().Be(new MoneyCount(535m, 2));
        d.Drafts.Should().Be(1);
        d.SalesThisMonth.Should().Be(new MoneyCount(107m, 1));
        d.MonthlySales.Should().HaveCount(6);
        d.MonthlySales[^1].Period.Should().Be("202612");
        d.MonthlySales.Single(m => m.Period == "202610").Total.Should().Be(214m + 321m + 428m);
        d.TopBalances.Should().ContainSingle().Which.Balance.Should().Be(642m);
    }

    [Fact]
    public async Task Statement_runs_a_balance_over_invoices_payments_and_credit_notes()
    {
        var acme = new Customer("Acme", "0105536000313", "00000", null, null, null, Now);
        _customers.Add(acme);
        var invoice = Issued(acme, 1000m, Now, null, "INV-202612-0001"); // 1,070
        _payments.Add(new Payment(invoice.Id, "RC-202612-0001", 500m, new DateOnly(2026, 12, 15), PaymentMethod.Cash, null, Now.AddMinutes(1)));
        _creditNotes.Items.Add(new CreditNote(invoice, "CN-202612-0001", 107m, "return", Now.AddMinutes(2)));

        var s = await Service().StatementAsync(acme.Id);

        s.Lines.Select(l => (l.Type, l.Debit, l.Credit, l.Balance)).Should().Equal(
            ("Invoice", 1070m, 0m, 1070m),
            ("Payment", 0m, 500m, 570m),
            ("CreditNote", 0m, 107m, 463m));
        s.ClosingBalance.Should().Be(463m);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
