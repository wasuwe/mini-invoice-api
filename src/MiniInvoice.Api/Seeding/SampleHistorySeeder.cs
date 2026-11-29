using Microsoft.EntityFrameworkCore;
using MiniInvoice.Application.CreditNotes;
using MiniInvoice.Application.Customers;
using MiniInvoice.Application.Invoices;
using MiniInvoice.Application.Payments;
using MiniInvoice.Domain.Invoices;
using MiniInvoice.Domain.Payments;
using MiniInvoice.Infrastructure.Persistence;

namespace MiniInvoice.Api.Seeding;

/// <summary>
/// Adds five months of trading before the current month, so the dashboard trend, AR aging and
/// the monthly sales-tax report have something to show: steady sales, a monthly cloud
/// subscription, payments, a credit note, and unpaid invoices that are now 1-30, 31-60, 61-90
/// and over 90 days overdue.
/// </summary>
/// <remarks>
/// Purely additive and idempotent (marker customer). It also runs on a database seeded before
/// history existed, such as the live demo, without touching what is already there.
/// </remarks>
public sealed class SampleHistorySeeder(
    CustomerService customers,
    InvoiceService invoices,
    PaymentService payments,
    CreditNoteService creditNotes,
    ICustomerRepository customerRepository,
    AppDbContext db,
    TimeProvider clock,
    ILogger<SampleHistorySeeder> logger)
{
    /// <summary>Tax ID of the first history customer; its presence means history is already seeded.</summary>
    public const string MarkerTaxId = "0105533000452";

    public const int Months = 5;

    /// <summary>Four a month plus four overdue ones.</summary>
    public const int InvoiceCount = 4 * Months + 4;

    private static readonly TimeSpan Thailand = TimeSpan.FromHours(7);

    /// <returns>True if history was added.</returns>
    public async Task<bool> SeedAsync(CancellationToken ct = default)
    {
        if (clock is not SeedClock)
        {
            logger.LogInformation("Clock cannot be set back; skipping sample history");
            return false;
        }

        if (await customerRepository.ExistsAsync(MarkerTaxId, "00000", excludeId: null, ct))
        {
            return false;
        }

        var currentMonth = Invoice.IssueDateFor(clock.GetUtcNow());
        var monthStart = new DateOnly(currentMonth.Year, currentMonth.Month, 1);
        DateTimeOffset At(int monthsBack, int day) =>
            new(monthStart.AddMonths(-monthsBack).AddDays(day - 1).ToDateTime(new TimeOnly(10, 0)), Thailand);
        DateTimeOffset DaysAgo(int days) => new(currentMonth.AddDays(-days).ToDateTime(new TimeOnly(11, 0)), Thailand);

        // ---------- customers (created "five months ago") ----------
        Guid riverside, changdee, kaset;
        using (SeedClock.TravelTo(At(Months, 1)))
        {
            riverside = (await customers.CreateAsync(new(
                "บริษัท ริมน้ำ ฮอสพิทาลิตี้ จำกัด", MarkerTaxId, null,
                "88 ถนนเจริญกรุง แขวงบางรัก เขตบางรัก กรุงเทพมหานคร 10500", "finance@riverside.example", "02-234-5678"), ct)).Id;
            changdee = (await customers.CreateAsync(new(
                "ห้างหุ้นส่วนจำกัด ช่างดี การช่าง", "0103547001128", null,
                "45/7 ถนนแจ้งวัฒนะ ตำบลบางตลาด อำเภอปากเกร็ด นนทบุรี 11120", null, "02-987-6543"), ct)).Id;
            kaset = (await customers.CreateAsync(new(
                "บริษัท เกษตรก้าวหน้า จำกัด", "0505558002731", null,
                "200 หมู่ 1 ตำบลแม่เหียะ อำเภอเมืองเชียงใหม่ เชียงใหม่ 50100", "acc@kaset.example", "053-888-999"), ct)).Id;
        }

        // Existing sample customers and products, when the main seeder created them.
        var siamTech = await CustomerIdAsync(SampleDataSeeder.MarkerTaxId, "00000", ct);
        var siamTechChiangMai = await CustomerIdAsync(SampleDataSeeder.MarkerTaxId, "00001", ct);
        var thaiRungrueang = await CustomerIdAsync("0105555123450", "00000", ct);
        var products = await db.Products.AsNoTracking().ToDictionaryAsync(p => p.Sku, p => p.Id, ct);
        Guid? Product(string sku) => products.TryGetValue(sku, out var id) ? id : null;
        InvoiceLineRequest Line(string sku, string description, string unit, decimal quantity, decimal price, decimal discount = 0) =>
            Product(sku) is { } id
                ? new(id, null, null, quantity, null, discount)
                : new(null, description, unit, quantity, price, discount);

        // Everything is scheduled first and then run in date order, so invoice, receipt and credit
        // note numbers follow the calendar the way a real ledger does.
        var plan = new List<(DateTimeOffset At, int Order, Func<Task> Run)>();
        var issued = new Dictionary<string, InvoiceResponse>();
        var credited = new Dictionary<string, decimal>();
        void Bill(string key, DateTimeOffset at, Guid customer, VatMode vat, decimal wht, string? notes, params InvoiceLineRequest[] lines) =>
            plan.Add((at, 0, async () => issued[key] = await IssueAsync(at, customer, vat, wht, notes, lines, ct)));
        void Pay(string key, DateTimeOffset at, decimal? amount, PaymentMethod method, string? reference = null) =>
            plan.Add((at, 1, () => PayAsync(at, issued[key], amount ?? issued[key].AmountDue - credited.GetValueOrDefault(key), method, reference, ct)));
        void Credit(string key, DateTimeOffset at, decimal amount, string reason) =>
            plan.Add((at, 1, async () =>
            {
                using var _ = SeedClock.TravelTo(at);
                await creditNotes.IssueAsync(issued[key].Id, new(amount, reason), ct);
                credited[key] = credited.GetValueOrDefault(key) + amount;
            }));

        // Regular trading, all settled: project work, hardware, a monthly cloud subscription and
        // consulting for the newer customers. Sales grow month by month.
        for (var k = Months; k >= 1; k--)
        {
            var devDays = new[] { 0, 10, 8, 7, 5, 4 }[k];
            Bill($"project{k}", At(k, 3), siamTech ?? riverside, VatMode.Exclusive, 3m, $"งานพัฒนาระบบ งวดที่ {Months - k + 1}",
                Line("SVC-DEV", "พัฒนาซอฟต์แวร์ (รายวัน)", "วัน", devDays, 12_000m), Line("SVC-CONSULT", "ที่ปรึกษาระบบ (รายชั่วโมง)", "ชั่วโมง", 2 * k + 4, 2_500m));
            Pay($"project{k}", At(k, 24), null, PaymentMethod.BankTransfer, $"SCB-{k:00}24");

            Bill($"hardware{k}", At(k, 8), thaiRungrueang ?? changdee, VatMode.Exclusive, 0m, null,
                Line("HW-LAPTOP", "โน้ตบุ๊ก 14 นิ้ว", "เครื่อง", k % 2 + 1, 32_900m), Line("HW-MOUSE", "เมาส์ไร้สาย", "ชิ้น", 5, 590m, 150m));
            if (k == 4)
            {
                Credit($"hardware{k}", At(k, 18), 631.30m, "รับคืนเมาส์ 1 ชิ้น (สีไม่ตรงตามสั่ง)");
            }

            Pay($"hardware{k}", At(k, 27), null, PaymentMethod.Cheque, $"CHQ-{k:00}0027");

            Bill($"cloud{k}", At(k, 15), siamTechChiangMai ?? riverside, VatMode.Inclusive, 0m, null,
                Line("SUB-CLOUD", "บริการคลาวด์ (รายเดือน)", "เดือน", 1, 4_990m));
            Pay($"cloud{k}", At(k, 18), null, PaymentMethod.CreditCard);

            var other = (k % 3) switch { 0 => kaset, 1 => changdee, _ => riverside };
            Bill($"service{k}", At(k, 20), other, VatMode.Exclusive, 0m, null,
                Line("SVC-CONSULT", "ที่ปรึกษาระบบ (รายชั่วโมง)", "ชั่วโมง", 6 + k, 2_500m), new(null, "ค่าเดินทางและที่พัก", "เที่ยว", 1, 1_800m));
            Pay($"service{k}", At(k, 28), null, PaymentMethod.BankTransfer);
        }

        // Unpaid invoices dated from today (30-day terms), so every aging bucket has one whatever
        // the day of the month: about 15, 45, 75 and 120 days overdue. All fall before this month.
        Bill("late15", DaysAgo(45), thaiRungrueang ?? changdee, VatMode.Exclusive, 0m, null,
            Line("HW-LAPTOP", "โน้ตบุ๊ก 14 นิ้ว", "เครื่อง", 1, 32_900m));
        Bill("late45", DaysAgo(75), riverside, VatMode.Exclusive, 0m, "ระบบจองห้องพัก ส่วนขยาย",
            Line("SVC-DEV", "พัฒนาซอฟต์แวร์ (รายวัน)", "วัน", 3, 12_000m));
        Pay("late45", DaysAgo(50), 15_000m, PaymentMethod.BankTransfer, "BBL-PART-01");
        Bill("late75", DaysAgo(105), changdee, VatMode.Exclusive, 0m, null,
            Line("SVC-CONSULT", "ที่ปรึกษาระบบ (รายชั่วโมง)", "ชั่วโมง", 8, 2_500m));
        Bill("late120", DaysAgo(150), kaset, VatMode.Exclusive, 3m, "ติดตั้งระบบบัญชีสาขาเชียงใหม่",
            Line("SVC-CONSULT", "ที่ปรึกษาระบบ (รายชั่วโมง)", "ชั่วโมง", 10, 2_500m), new(null, "ค่าเดินทางและที่พัก", "เที่ยว", 1, 1_800m));

        foreach (var step in plan.OrderBy(p => p.At).ThenBy(p => p.Order))
        {
            await step.Run();
        }

        var created = issued.Count;
        logger.LogInformation("Seeded {Months} months of sample history: 3 customers, {Count} invoices", Months, created);
        return true;
    }

    private async Task<Guid?> CustomerIdAsync(string taxId, string branch, CancellationToken ct) =>
        await db.Customers.AsNoTracking().Where(c => c.TaxId == taxId && c.BranchCode == branch).Select(c => (Guid?)c.Id).FirstOrDefaultAsync(ct);

    private async Task<InvoiceResponse> IssueAsync(
        DateTimeOffset at, Guid customerId, VatMode vat, decimal withholding, string? notes, IReadOnlyList<InvoiceLineRequest> lines, CancellationToken ct)
    {
        using var _ = SeedClock.TravelTo(at);
        var due = Invoice.IssueDateFor(at).AddDays(30);
        var draft = await invoices.CreateDraftAsync(new(customerId, vat, withholding, due, notes, lines), ct);
        return await invoices.IssueAsync(draft.Id, ct);
    }

    private async Task PayAsync(DateTimeOffset at, InvoiceResponse invoice, decimal amount, PaymentMethod method, string? reference, CancellationToken ct)
    {
        using var _ = SeedClock.TravelTo(at);
        await payments.RecordAsync(invoice.Id, $"seed-history-{invoice.Id}", new(amount, Invoice.IssueDateFor(at), method, reference), ct);
    }
}
