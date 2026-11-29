using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using MiniInvoice.Api.Seeding;
using MiniInvoice.Domain.Users;
using MiniInvoice.IntegrationTests.Infrastructure;

namespace MiniInvoice.IntegrationTests;

/// <summary>Sign-in and who may do what, on the demo host (which seeds one user per role).</summary>
public class AuthorizationTests(DemoApiFactory factory) : IClassFixture<DemoApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    [Fact]
    public async Task Anonymous_callers_get_401_except_on_public_endpoints()
    {
        var client = factory.CreateClient().Anonymous();

        (await client.GetAsync("/api/v1/invoices")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await client.GetAsync("/health/live")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync("/")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync("/swagger/v1/swagger.json")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Password_sign_in_returns_a_working_token_and_hides_which_part_was_wrong()
    {
        var client = factory.CreateClient().Anonymous();

        var ok = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = "Accountant@Demo.Local ", password = SampleDataSeeder.DefaultDemoPassword });
        ok.StatusCode.Should().Be(HttpStatusCode.OK);
        var login = await ok.Content.ReadFromJsonAsync<LoginDto>(Json);
        login!.User.Role.Should().Be("Accountant");

        client.DefaultRequestHeaders.Authorization = new("Bearer", login.AccessToken);
        var me = await client.GetFromJsonAsync<MeDto>("/api/v1/auth/me");
        me!.Role.Should().Be("Accountant");

        var wrongPassword = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = "accountant@demo.local", password = "nope" });
        var unknownUser = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = "ghost@demo.local", password = "nope" });
        wrongPassword.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        unknownUser.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var a = await wrongPassword.Content.ReadFromJsonAsync<ProblemDto>();
        var b = await unknownUser.Content.ReadFromJsonAsync<ProblemDto>();
        a.Should().Be(b, "the response must not reveal whether the account exists");
    }

    [Theory]
    [InlineData(UserRole.Admin)]
    [InlineData(UserRole.Accountant)]
    [InlineData(UserRole.Sales)]
    [InlineData(UserRole.Auditor)]
    public async Task Demo_sign_in_works_for_every_role(UserRole role)
    {
        var client = factory.CreateClient().Anonymous();

        var response = await client.PostAsJsonAsync("/api/v1/auth/demo-login", new { role = role.ToString() });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<LoginDto>(Json))!.User.Role.Should().Be(role.ToString());
    }

    [Fact]
    public async Task Sales_can_draft_but_not_issue_or_take_money()
    {
        var sales = factory.CreateClient().SignInAs(factory.Services, UserRole.Sales);
        var customerId = await CreateCustomerAsync(sales);
        var draftId = await CreateDraftAsync(sales, customerId);

        (await sales.PostAsync($"/api/v1/invoices/{draftId}/issue", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await sales.GetAsync("/api/v1/reports/sales-tax?period=202611")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await sales.PostAsJsonAsync("/api/v1/products", new { sku = "X-1", name = "x", unit = "ea", unitPrice = 1 }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Auditor_reads_everything_and_changes_nothing()
    {
        var auditor = factory.CreateClient().SignInAs(factory.Services, UserRole.Auditor);

        (await auditor.GetAsync("/api/v1/invoices")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await auditor.GetAsync("/api/v1/reports/sales-tax?period=202611")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await auditor.PostAsJsonAsync("/api/v1/customers", new { name = "x", taxId = "0105536000313" }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await auditor.GetAsync("/api/v1/auth/users")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Accountant_issues_and_the_audit_trail_names_who_did_what()
    {
        var sales = await DemoLoginAsync(UserRole.Sales);
        var accountant = await DemoLoginAsync(UserRole.Accountant);
        var customerId = await CreateCustomerAsync(sales);
        var draftId = await CreateDraftAsync(sales, customerId);

        (await accountant.PostAsync($"/api/v1/invoices/{draftId}/issue", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        var audit = await accountant.GetFromJsonAsync<PageDto<AuditDto>>($"/api/v1/invoices/{draftId}/audit", Json);
        audit!.Items.Select(a => (a.Action, a.Actor)).Should().Equal(
            ("DraftCreated", "ธนพล ฝ่ายขาย"),
            ("Issued", "วิภา ฝ่ายบัญชี"));
    }

    [Fact]
    public async Task Only_admin_lists_users()
    {
        var admin = factory.CreateClient();

        var users = await admin.GetFromJsonAsync<List<UserDto>>("/api/v1/auth/users", Json);

        users!.Select(u => u.Role).Should().Contain(["Admin", "Accountant", "Sales", "Auditor"]);
    }

    private async Task<HttpClient> DemoLoginAsync(UserRole role)
    {
        var client = factory.CreateClient().Anonymous();
        var login = await (await client.PostAsJsonAsync("/api/v1/auth/demo-login", new { role = role.ToString() }))
            .Content.ReadFromJsonAsync<LoginDto>(Json);
        client.DefaultRequestHeaders.Authorization = new("Bearer", login!.AccessToken);
        return client;
    }

    private static async Task<Guid> CreateCustomerAsync(HttpClient client)
    {
        var digits = Enumerable.Range(0, 12).Select(_ => Random.Shared.Next(10)).ToArray();
        var taxId = string.Concat(digits) + (11 - digits.Select((d, i) => d * (13 - i)).Sum() % 11) % 10;
        var response = await client.PostAsJsonAsync("/api/v1/customers", new { name = "Auth test", taxId });
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<IdDto>())!.Id;
    }

    private static async Task<Guid> CreateDraftAsync(HttpClient client, Guid customerId)
    {
        var response = await client.PostAsJsonAsync("/api/v1/invoices", new
        {
            customerId,
            vatMode = "Exclusive",
            withholdingTaxRate = 0,
            lines = new object[] { new { description = "Fee", unit = "job", quantity = 1, unitPrice = 100m } },
        });
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<IdDto>())!.Id;
    }

    private sealed record IdDto(Guid Id);

    private sealed record ProblemDto(int Status, string Title, string Detail);

    private sealed record UserDto(Guid Id, string Email, string Role);

    private sealed record LoginDto(string AccessToken, DateTimeOffset ExpiresAt, UserDto User);

    private sealed record MeDto(string Id, string Name, string Email, string Role);

    private sealed record AuditDto(string Action, string Actor);

    private sealed record PageDto<T>(IReadOnlyList<T> Items);
}
