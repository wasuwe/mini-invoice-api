using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using MiniInvoice.Domain.Users;
using MiniInvoice.IntegrationTests.Infrastructure;

namespace MiniInvoice.IntegrationTests;

public class SettingsTests(DemoApiFactory factory) : IClassFixture<DemoApiFactory>
{
    [Fact]
    public async Task Admin_updates_the_company_profile_and_everyone_reads_it()
    {
        var admin = factory.CreateClient();
        var before = await admin.GetFromJsonAsync<SettingsDto>("/api/v1/settings");
        before!.Company.Name.Should().Contain("ตัวอย่าง", "defaults come from configuration until saved");
        before.Approvals.Enabled.Should().BeTrue("maker-checker is on in demo mode");
        before.Approvals.CreditNoteLimit.Should().Be(10_000m);

        var update = await admin.PutAsJsonAsync("/api/v1/settings/company", new
        {
            name = "บริษัท ทดสอบการตั้งค่า จำกัด",
            taxId = "0105536000313",
            branchCode = "00000",
            address = "99 ถนนทดสอบ กรุงเทพมหานคร",
            phone = "02-111-2222",
            footerNote = (string?)null,
        });
        update.StatusCode.Should().Be(HttpStatusCode.OK);

        var sales = factory.CreateClient().SignInAs(factory.Services, UserRole.Sales);
        (await sales.GetFromJsonAsync<SettingsDto>("/api/v1/settings"))!.Company.Name.Should().Be("บริษัท ทดสอบการตั้งค่า จำกัด");
    }

    [Fact]
    public async Task Only_admin_may_change_it_and_the_tax_id_is_validated()
    {
        var accountant = factory.CreateClient().SignInAs(factory.Services, UserRole.Accountant);
        var body = new { name = "x", taxId = "0105536000313", branchCode = "00000", address = "x" };
        (await accountant.PutAsJsonAsync("/api/v1/settings/company", body)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var admin = factory.CreateClient();
        var bad = await admin.PutAsJsonAsync("/api/v1/settings/company", body with { taxId = "0105536000314" });
        bad.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private sealed record CompanyDto(string Name, string TaxId, string BranchCode, string Address);

    private sealed record ApprovalsDto(bool Enabled, decimal CreditNoteLimit);

    private sealed record SettingsDto(CompanyDto Company, ApprovalsDto Approvals);
}
