using FluentAssertions;
using MiniInvoice.Domain.CreditNotes;
using MiniInvoice.Domain.Invoices;

namespace MiniInvoice.UnitTests.Domain;

public class CreditNoteTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 3, 0, 0, TimeSpan.Zero);
    private static readonly CustomerSnapshot Buyer = new(Guid.NewGuid(), "Acme", "0105536000313", "00000", null);

    private static Invoice IssuedInvoice(decimal price = 1000m)
    {
        var invoice = Invoice.CreateDraft(Buyer, VatMode.Exclusive, 0m, null, null, [new(null, "Item", "ea", 1, price, 0)], Now);
        invoice.Issue("INV-202611-0001", Now);
        return invoice; // total = price × 1.07
    }

    [Fact]
    public void Vat_is_backed_out_of_the_credited_amount()
    {
        var note = new CreditNote(IssuedInvoice(), "CN-202611-0001", 107m, "Returned goods", Now);

        note.VatAmount.Should().Be(7m);
        note.NetAmount.Should().Be(100m);
        note.IssueDate.Should().Be(new DateOnly(2026, 11, 29));
    }

    [Fact]
    public void Credit_reduces_the_balance_and_a_full_credit_settles_the_invoice()
    {
        var invoice = IssuedInvoice(); // 1,070.00

        invoice.ApplyCredit(70m, Now);
        invoice.Balance.Should().Be(1000m);
        invoice.Status.Should().Be(InvoiceStatus.Issued);

        invoice.ApplyCredit(1000m, Now);
        invoice.Balance.Should().Be(0m);
        invoice.Status.Should().Be(InvoiceStatus.Paid);
    }

    [Fact]
    public void Cannot_credit_more_than_the_total()
    {
        var invoice = IssuedInvoice();
        invoice.ApplyCredit(1000m, Now);

        var act = () => invoice.ApplyCredit(70.01m, Now);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Credit_after_full_payment_leaves_a_refund_due()
    {
        var invoice = IssuedInvoice();
        invoice.ApplyPayment(1070m, Now);

        invoice.ApplyCredit(107m, Now);

        invoice.Balance.Should().Be(-107m, "the customer is owed a refund");
        invoice.Status.Should().Be(InvoiceStatus.Paid);
    }

    [Fact]
    public void Credited_invoice_cannot_be_voided_and_draft_cannot_be_credited()
    {
        var invoice = IssuedInvoice();
        invoice.ApplyCredit(10m, Now);
        var draft = Invoice.CreateDraft(Buyer, VatMode.Exclusive, 0m, null, null, [new(null, "Item", "ea", 1, 10m, 0)], Now);

        invoice.Invoking(i => i.Void("x", Now)).Should().Throw<InvalidOperationException>();
        draft.Invoking(d => d.ApplyCredit(1m, Now)).Should().Throw<InvalidOperationException>();
    }
}
