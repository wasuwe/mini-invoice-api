using System.Globalization;
using MiniInvoice.Application.Common;
using MiniInvoice.Application.CreditNotes;
using MiniInvoice.Application.Customers;
using MiniInvoice.Application.Invoices;
using MiniInvoice.Application.Payments;
using MiniInvoice.Domain.Invoices;

namespace MiniInvoice.Application.Reports;

public sealed record MoneyCount(decimal Amount, int Count);

public sealed record AgingBucket(string Key, string Label, decimal Amount, int Count);

public sealed record MonthlySales(string Period, decimal Total, int Count);

public sealed record CustomerBalance(Guid CustomerId, string CustomerName, decimal Balance, int OpenInvoices);

/// <summary>Home-page figures. Amounts are invoice totals incl. VAT; balances are what is still owed.</summary>
public sealed record DashboardResponse(
    DateOnly AsOf,
    string Period,
    MoneyCount SalesThisMonth,
    MoneyCount SalesLastMonth,
    MoneyCount Outstanding,
    MoneyCount Overdue,
    int Drafts,
    IReadOnlyList<AgingBucket> Aging,
    IReadOnlyList<MonthlySales> MonthlySales,
    IReadOnlyList<CustomerBalance> TopBalances);

public sealed record StatementLine(
    DateOnly Date,
    string Type,
    string DocumentNumber,
    string? Reference,
    string Description,
    decimal Debit,
    decimal Credit,
    decimal Balance);

/// <summary>รายการเดินบัญชีลูกหนี้: every document affecting what the customer owes, with a running balance.</summary>
public sealed record CustomerStatement(
    Guid CustomerId,
    string CustomerName,
    string CustomerTaxId,
    DateOnly AsOf,
    IReadOnlyList<StatementLine> Lines,
    decimal ClosingBalance);

public sealed class DashboardService(
    IInvoiceRepository invoices,
    IPaymentRepository payments,
    ICreditNoteRepository creditNotes,
    ICustomerRepository customers,
    TimeProvider clock)
{
    private const int Months = 6;

    public async Task<DashboardResponse> BuildAsync(CancellationToken ct = default)
    {
        var today = Invoice.IssueDateFor(clock.GetUtcNow());
        var thisMonth = new DateOnly(today.Year, today.Month, 1);
        var firstMonth = thisMonth.AddMonths(-(Months - 1));

        var all = await invoices.ListForDashboardAsync(firstMonth, ct);
        var live = all.Where(i => i.Status != InvoiceStatus.Void && i.DocumentNumber is not null).ToList();

        static string PeriodOf(DateOnly d) => d.ToString("yyyyMM", CultureInfo.InvariantCulture);
        MoneyCount SalesIn(DateOnly month)
        {
            var inMonth = live.Where(i => i.IssueDate is { } d && d.Year == month.Year && d.Month == month.Month).ToList();
            return new MoneyCount(inMonth.Sum(i => i.Total), inMonth.Count);
        }

        var open = live.Where(i => i.Status == InvoiceStatus.Issued && i.Balance > 0).ToList();
        var overdue = open.Where(i => i.DueDate < today).ToList();

        var aging = new (string Key, string Label, Func<int?, bool> Match)[]
        {
            ("current", "ยังไม่ถึงกำหนด", d => d is null || d <= 0),
            ("1-30", "เกิน 1–30 วัน", d => d is >= 1 and <= 30),
            ("31-60", "เกิน 31–60 วัน", d => d is >= 31 and <= 60),
            ("61-90", "เกิน 61–90 วัน", d => d is >= 61 and <= 90),
            ("90+", "เกิน 90 วัน", d => d > 90),
        }.Select(b =>
        {
            var items = open.Where(i => b.Match(i.DueDate is { } due ? today.DayNumber - due.DayNumber : null)).ToList();
            return new AgingBucket(b.Key, b.Label, items.Sum(i => i.Balance), items.Count);
        }).ToList();

        var monthly = Enumerable.Range(0, Months)
            .Select(n => firstMonth.AddMonths(n))
            .Select(m => { var s = SalesIn(m); return new MonthlySales(PeriodOf(m), s.Amount, s.Count); })
            .ToList();

        var top = open.GroupBy(i => (i.CustomerId, i.CustomerName))
            .Select(g => new CustomerBalance(g.Key.CustomerId, g.Key.CustomerName, g.Sum(i => i.Balance), g.Count()))
            .OrderByDescending(c => c.Balance).Take(5).ToList();

        return new DashboardResponse(
            today,
            PeriodOf(thisMonth),
            SalesIn(thisMonth),
            SalesIn(thisMonth.AddMonths(-1)),
            new MoneyCount(open.Sum(i => i.Balance), open.Count),
            new MoneyCount(overdue.Sum(i => i.Balance), overdue.Count),
            all.Count(i => i.Status == InvoiceStatus.Draft),
            aging,
            monthly,
            top);
    }

    public async Task<CustomerStatement> StatementAsync(Guid customerId, CancellationToken ct = default)
    {
        var customer = await customers.FindAsync(customerId, ct) ?? throw new NotFoundException("Customer", customerId);
        var docs = (await invoices.ListNumberedForCustomerAsync(customerId, ct)).ToList();
        var ids = docs.Select(i => i.Id).ToList();
        var byId = docs.ToDictionary(i => i.Id);

        var entries = new List<(DateOnly Date, DateTimeOffset At, StatementLine Line)>();
        foreach (var i in docs)
        {
            var isVoid = i.Status == InvoiceStatus.Void;
            entries.Add((i.IssueDate!.Value, i.IssuedAt!.Value, new StatementLine(
                i.IssueDate.Value, "Invoice", i.DocumentNumber!, null,
                isVoid ? $"ใบแจ้งหนี้ (ยกเลิก: {i.VoidReason})" : "ใบแจ้งหนี้",
                isVoid ? 0m : i.AmountDue, 0m, 0m)));
        }

        if (ids.Count > 0)
        {
            foreach (var p in await payments.ListForInvoicesAsync(ids, ct))
            {
                entries.Add((p.PaidOn, p.CreatedAt, new StatementLine(
                    p.PaidOn, "Payment", p.ReceiptNumber, byId[p.InvoiceId].DocumentNumber, "รับชำระ", 0m, p.Amount, 0m)));
            }

            foreach (var c in await creditNotes.ListForInvoicesAsync(ids, ct))
            {
                entries.Add((c.IssueDate, c.CreatedAt, new StatementLine(
                    c.IssueDate, "CreditNote", c.DocumentNumber, byId[c.InvoiceId].DocumentNumber, $"ใบลดหนี้: {c.Reason}", 0m, c.Amount, 0m)));
            }
        }

        var running = 0m;
        var lines = entries.OrderBy(e => e.Date).ThenBy(e => e.At).Select(e =>
        {
            running += e.Line.Debit - e.Line.Credit;
            return e.Line with { Balance = running };
        }).ToList();

        return new CustomerStatement(customer.Id, customer.Name, customer.TaxId, Invoice.IssueDateFor(clock.GetUtcNow()), lines, running);
    }
}
