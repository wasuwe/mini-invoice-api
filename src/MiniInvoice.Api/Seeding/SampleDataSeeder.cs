using MiniInvoice.Application.Approvals;
using MiniInvoice.Application.Auth;
using MiniInvoice.Application.Common;
using MiniInvoice.Application.Customers;
using MiniInvoice.Application.Invoices;
using MiniInvoice.Application.Payments;
using MiniInvoice.Application.Products;
using MiniInvoice.Domain.Approvals;
using MiniInvoice.Domain.Invoices;
using MiniInvoice.Domain.Payments;
using MiniInvoice.Domain.Users;

namespace MiniInvoice.Api.Seeding;

/// <summary>
/// Fills an empty development database with sample customers, products and invoices in every
/// status. Everything goes through the normal services, so document numbers, receipt numbers
/// and the MongoDB audit log are the same as for real requests.
/// </summary>
/// <remarks>
/// Runs only when <c>Database:SeedSampleData</c> is true. It is idempotent: if the marker
/// customer already exists it does nothing.
/// </remarks>
public sealed class SampleDataSeeder(
    CustomerService customers,
    ProductService products,
    InvoiceService invoices,
    PaymentService payments,
    ApprovalService approvals,
    ICustomerRepository customerRepository,
    IUserRepository userRepository,
    IPasswordHasher passwordHasher,
    IUnitOfWork unitOfWork,
    IConfiguration configuration,
    TimeProvider clock,
    ILogger<SampleDataSeeder> logger)
{
    /// <summary>Tax ID of the first sample customer; its presence means the data is already seeded.</summary>
    public const string MarkerTaxId = "0105536000313";

    /// <summary>Password of the sample users unless <c>Auth:DemoPassword</c> overrides it.</summary>
    public const string DefaultDemoPassword = "Demo@1234";

    /// <summary>The sample users, one per role: admin@demo.local, accountant@demo.local, ...</summary>
    public static readonly IReadOnlyList<(string Email, string Name, UserRole Role)> DemoUsers =
    [
        ("admin@demo.local", "สมศักดิ์ ผู้ดูแลระบบ", UserRole.Admin),
        ("accountant@demo.local", "วิภา ฝ่ายบัญชี", UserRole.Accountant),
        ("sales@demo.local", "ธนพล ฝ่ายขาย", UserRole.Sales),
        ("auditor@demo.local", "กมลา ผู้ตรวจสอบ", UserRole.Auditor),
    ];

    /// <returns>True if data was added, false if it was already there.</returns>
    public async Task<bool> SeedAsync(CancellationToken ct = default)
    {
        await SeedUsersAsync(ct);

        if (await customerRepository.ExistsAsync(MarkerTaxId, "00000", excludeId: null, ct))
        {
            logger.LogInformation("Sample data already present; skipping seed");
            return false;
        }

        // ---------- customers ----------
        var siamTech = await customers.CreateAsync(new(
            "บริษัท สยามเทค โซลูชั่น จำกัด", MarkerTaxId, "00000",
            "99/9 ถนนพระราม 9 แขวงห้วยขวาง เขตห้วยขวาง กรุงเทพมหานคร 10310", "ap@siamtech.example", "02-123-4567"), ct);

        var siamTechChiangMai = await customers.CreateAsync(new(
            "บริษัท สยามเทค โซลูชั่น จำกัด (สาขาเชียงใหม่)", MarkerTaxId, "00001",
            "123 ถนนนิมมานเหมินท์ ตำบลสุเทพ อำเภอเมืองเชียงใหม่ เชียงใหม่ 50200", "cnx@siamtech.example", "053-123-456"), ct);

        var thaiRungrueang = await customers.CreateAsync(new(
            "บริษัท ไทยรุ่งเรือง เทรดดิ้ง จำกัด", "0105555123450", null,
            "55 ถนนสุขุมวิท แขวงคลองเตย เขตคลองเตย กรุงเทพมหานคร 10110", "account@thairung.example", null), ct);

        var somchai = await customers.CreateAsync(new(
            "นายสมชาย ใจดี", "3100100012349", null,
            "12/3 หมู่ 4 ตำบลบางพูด อำเภอปากเกร็ด นนทบุรี 11120", null, "081-234-5678"), ct);

        // ---------- products ----------
        var consulting = await products.CreateAsync(new("SVC-CONSULT", "ที่ปรึกษาระบบ (รายชั่วโมง)", "ชั่วโมง", 2_500m), ct);
        var development = await products.CreateAsync(new("SVC-DEV", "พัฒนาซอฟต์แวร์ (รายวัน)", "วัน", 12_000m), ct);
        var laptop = await products.CreateAsync(new("HW-LAPTOP", "โน้ตบุ๊ก 14 นิ้ว", "เครื่อง", 32_900m), ct);
        var mouse = await products.CreateAsync(new("HW-MOUSE", "เมาส์ไร้สาย", "ชิ้น", 590m), ct);
        var cloud = await products.CreateAsync(new("SUB-CLOUD", "บริการคลาวด์ (รายเดือน)", "เดือน", 4_990m), ct);

        var today = Invoice.IssueDateFor(clock.GetUtcNow());
        var due = today.AddDays(30);

        // 1. Draft: services with 3% withholding tax, not issued yet.
        await invoices.CreateDraftAsync(new(siamTech.Id, VatMode.Exclusive, 3m, due, "งานวางระบบ ERP เฟส 1",
        [
            new(consulting.Id, null, null, 10, null),
            new(development.Id, null, null, 5, null),
        ]), ct);

        // 2. Issued, unpaid: hardware with a line discount.
        var hardware = await invoices.CreateDraftAsync(new(thaiRungrueang.Id, VatMode.Exclusive, 0m, due, null,
        [
            new(laptop.Id, null, null, 3, null),
            new(mouse.Id, null, null, 3, null, Discount: 270m),
        ]), ct);
        await invoices.IssueAsync(hardware.Id, ct);

        // 3. Paid in full: VAT-inclusive subscription.
        var subscription = await invoices.CreateDraftAsync(new(siamTechChiangMai.Id, VatMode.Inclusive, 0m, due, null,
        [
            new(cloud.Id, "บริการคลาวด์ ประจำเดือนนี้", null, 1, null),
        ]), ct);
        var issuedSubscription = await invoices.IssueAsync(subscription.Id, ct);
        await payments.RecordAsync(subscription.Id, $"seed-{subscription.Id}",
            new(issuedSubscription.AmountDue, today, PaymentMethod.BankTransfer, "KBANK-TRX-0001"), ct);

        // 4. Partly paid: individual customer, a free-text line.
        var freelance = await invoices.CreateDraftAsync(new(somchai.Id, VatMode.Exclusive, 0m, due, null,
        [
            new(development.Id, null, null, 2, null),
            new(null, "ค่าเดินทาง", "เที่ยว", 1, 800m),
        ]), ct);
        await invoices.IssueAsync(freelance.Id, ct);
        await payments.RecordAsync(freelance.Id, $"seed-{freelance.Id}",
            new(10_000m, today, PaymentMethod.Cash, null), ct);

        // 5. Void: issued by mistake, then cancelled. Keeps its number.
        var mistake = await invoices.CreateDraftAsync(new(thaiRungrueang.Id, VatMode.Exclusive, 0m, due, null,
        [
            new(mouse.Id, null, null, 10, null),
        ]), ct);
        await invoices.IssueAsync(mistake.Id, ct);
        // Voiding goes through maker-checker like any real void: requested, then approved.
        var voidRequest = await approvals.RequestAsync(new(ApprovalKind.VoidInvoice, mistake.Id, null, "ออกใบแจ้งหนี้ผิดลูกค้า"), ct);
        await approvals.ApproveAsync(voidRequest.Id, new("ตรวจสอบแล้ว ออกใบใหม่ให้ลูกค้าที่ถูกต้อง"), ct);

        // 6. A large credit note waiting for approval, so the approvals queue is not empty.
        await approvals.RequestAsync(new(ApprovalKind.CreditNote, hardware.Id, 35_203m, "รับคืนโน้ตบุ๊ก 1 เครื่อง (ชำรุดจากการขนส่ง)"), ct);

        logger.LogInformation("Seeded sample data: 4 customers, 5 products, 5 invoices");
        return true;
    }

    /// <summary>Adds any missing sample user (idempotent per email).</summary>
    private async Task SeedUsersAsync(CancellationToken ct)
    {
        var password = configuration["Auth:DemoPassword"] is { Length: > 0 } configured ? configured : DefaultDemoPassword;
        var added = 0;
        foreach (var (email, name, role) in DemoUsers)
        {
            if (await userRepository.FindByEmailAsync(email, ct) is not null)
            {
                continue;
            }

            var user = new AppUser(email, name, role, clock.GetUtcNow());
            user.SetPasswordHash(passwordHasher.Hash(user, password));
            userRepository.Add(user);
            added++;
        }

        if (added > 0)
        {
            await unitOfWork.SaveChangesAsync(ct);
            logger.LogInformation("Seeded {Count} demo users", added);
        }
    }
}

public static class SampleDataSeederExtensions
{
    public static async Task SeedSampleDataAsync(this IServiceProvider services, CancellationToken ct = default)
    {
        await using (var scope = services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<SampleDataSeeder>().SeedAsync(ct);
        }

        // Earlier months for trends, aging and monthly reports; also back-fills older databases.
        await using (var scope = services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<SampleHistorySeeder>().SeedAsync(ct);
        }
    }
}
