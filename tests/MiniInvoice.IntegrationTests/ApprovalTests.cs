using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using MiniInvoice.Domain.Documents;
using MiniInvoice.Domain.Users;
using MiniInvoice.IntegrationTests.Infrastructure;

namespace MiniInvoice.IntegrationTests;

public class SqliteApprovalTests(DemoApiFactory factory) : ApprovalTests<DemoApiFactory>(factory);

/// <summary>Postgres relies on xmin to stop two approvers from both carrying out the action.</summary>
public class PostgresApprovalTests(PostgresDemoFactory factory) : ApprovalTests<PostgresDemoFactory>(factory);

/// <summary>Maker-checker on the demo host (approvals are on in demo mode, credit-note limit 10,000).</summary>
public abstract class ApprovalTests<TFactory>(TFactory factory) : IClassFixture<TFactory>
    where TFactory : Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private HttpClient As(UserRole role) => factory.CreateClient().SignInAs(factory.Services, role);

    [Fact]
    public async Task Void_needs_a_second_person_and_approval_performs_it()
    {
        var accountant = As(UserRole.Accountant);
        var invoiceId = await IssuedInvoiceAsync(accountant, 1000m);

        var direct = await accountant.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/void", new { reason = "wrong customer" });
        direct.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await direct.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("approvalRequired").GetBoolean().Should().BeTrue();

        var request = await RequestAsync(accountant, new { kind = "VoidInvoice", invoiceId, reason = "wrong customer" });

        (await accountant.PostAsJsonAsync($"/api/v1/approvals/{request.Id}/approve", new { note = "self" }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden, "the requester cannot approve their own request");

        var approved = await As(UserRole.Admin).PostAsJsonAsync($"/api/v1/approvals/{request.Id}/approve", new { note = "checked" });
        approved.StatusCode.Should().Be(HttpStatusCode.OK, await approved.Content.ReadAsStringAsync());

        var invoice = await accountant.GetFromJsonAsync<JsonElement>($"/api/v1/invoices/{invoiceId}", Json);
        invoice.GetProperty("status").GetString().Should().Be("Void");
        var actions = (await accountant.GetFromJsonAsync<JsonElement>($"/api/v1/invoices/{invoiceId}/audit", Json))
            .GetProperty("items").EnumerateArray().Select(a => a.GetProperty("action").GetString()).ToList();
        actions.Should().ContainInOrder("ApprovalRequested", "Voided", "ApprovalApproved");
    }

    [Fact]
    public async Task Approving_a_void_closes_the_invoices_other_open_requests()
    {
        var accountant = As(UserRole.Accountant);
        var invoiceId = await IssuedInvoiceAsync(accountant, 50_000m);
        var credit = await RequestAsync(accountant, new { kind = "CreditNote", invoiceId, amount = 20_000m, reason = "return" });
        var voidRequest = await RequestAsync(accountant, new { kind = "VoidInvoice", invoiceId, reason = "wrong customer" });

        (await As(UserRole.Admin).PostAsJsonAsync($"/api/v1/approvals/{voidRequest.Id}/approve", new { note = "ok" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        var all = await accountant.GetFromJsonAsync<JsonElement>($"/api/v1/approvals?invoiceId={invoiceId}", Json);
        var creditStatus = all.GetProperty("items").EnumerateArray().Single(a => a.GetProperty("id").GetGuid() == credit.Id);
        creditStatus.GetProperty("status").GetString().Should().Be("Rejected");
        creditStatus.GetProperty("decisionNote").GetString().Should().Contain("voided");
    }

    [Fact]
    public async Task Small_credit_notes_go_straight_through_large_ones_need_approval()
    {
        var accountant = As(UserRole.Accountant);
        var invoiceId = await IssuedInvoiceAsync(accountant, 50_000m); // 53,500 total

        (await accountant.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/credit-notes", new { amount = 1_070m, reason = "small" }))
            .StatusCode.Should().Be(HttpStatusCode.Created);
        (await accountant.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/credit-notes", new { amount = 10_700m, reason = "large" }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);

        var request = await RequestAsync(accountant, new { kind = "CreditNote", invoiceId, amount = 10_700m, reason = "large" });
        var approved = await As(UserRole.Admin).PostAsJsonAsync($"/api/v1/approvals/{request.Id}/approve", new { note = (string?)null });
        approved.StatusCode.Should().Be(HttpStatusCode.OK, await approved.Content.ReadAsStringAsync());
        (await approved.Content.ReadFromJsonAsync<ApprovalDto>(Json))!.ResultReference.Should().MatchRegex($@"^CN-{DocumentNumbers.PeriodOf(DateTimeOffset.UtcNow)}-\d{{4}}$");

        var invoice = await accountant.GetFromJsonAsync<JsonElement>($"/api/v1/invoices/{invoiceId}", Json);
        invoice.GetProperty("creditedAmount").GetDecimal().Should().Be(11_770m);
    }

    [Fact]
    public async Task Rejected_request_changes_nothing_and_duplicates_are_refused()
    {
        var accountant = As(UserRole.Accountant);
        var invoiceId = await IssuedInvoiceAsync(accountant, 100m);
        var body = new { kind = "VoidInvoice", invoiceId, reason = "maybe" };
        var request = await RequestAsync(accountant, body);

        (await accountant.PostAsJsonAsync("/api/v1/approvals", body)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await As(UserRole.Admin).PostAsJsonAsync($"/api/v1/approvals/{request.Id}/reject", new { note = "" }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest, "a rejection needs a reason");

        var rejected = await As(UserRole.Admin).PostAsJsonAsync($"/api/v1/approvals/{request.Id}/reject", new { note = "invoice is correct" });
        rejected.StatusCode.Should().Be(HttpStatusCode.OK);
        (await accountant.GetFromJsonAsync<JsonElement>($"/api/v1/invoices/{invoiceId}", Json)).GetProperty("status").GetString().Should().Be("Issued");

        var pending = await accountant.GetFromJsonAsync<JsonElement>($"/api/v1/approvals?invoiceId={invoiceId}&status=Pending", Json);
        pending.GetProperty("totalCount").GetInt32().Should().Be(0);
        (await accountant.PostAsJsonAsync("/api/v1/approvals", body)).StatusCode.Should().Be(HttpStatusCode.Created, "a new request is allowed after a rejection");
    }

    [Fact]
    public async Task Sales_and_auditor_cannot_request_or_decide()
    {
        var accountant = As(UserRole.Accountant);
        var invoiceId = await IssuedInvoiceAsync(accountant, 100m);
        var request = await RequestAsync(accountant, new { kind = "VoidInvoice", invoiceId, reason = "x" });

        (await As(UserRole.Sales).PostAsJsonAsync("/api/v1/approvals", new { kind = "VoidInvoice", invoiceId, reason = "x" }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await As(UserRole.Auditor).PostAsJsonAsync($"/api/v1/approvals/{request.Id}/approve", new { note = "x" }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Concurrent_approvals_carry_out_the_action_once()
    {
        var accountant = As(UserRole.Accountant);
        var invoiceId = await IssuedInvoiceAsync(accountant, 50_000m);
        var request = await RequestAsync(accountant, new { kind = "CreditNote", invoiceId, amount = 20_000m, reason = "race" });

        // Five different approvers press "approve" at the same moment.
        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ =>
            As(UserRole.Admin).PostAsJsonAsync($"/api/v1/approvals/{request.Id}/approve", new { note = "ok" })));

        responses.Count(r => r.StatusCode == HttpStatusCode.OK).Should().Be(1);
        responses.Where(r => r.StatusCode != HttpStatusCode.OK).Should().OnlyContain(r => r.StatusCode == HttpStatusCode.Conflict);
        var notes = await accountant.GetFromJsonAsync<JsonElement>($"/api/v1/invoices/{invoiceId}/credit-notes", Json);
        notes.GetProperty("totalCount").GetInt32().Should().Be(1, "the credit note is issued exactly once");
    }

    private static async Task<ApprovalDto> RequestAsync(HttpClient client, object body)
    {
        var response = await client.PostAsJsonAsync("/api/v1/approvals", body);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<ApprovalDto>(Json))!;
    }

    private static async Task<Guid> IssuedInvoiceAsync(HttpClient client, decimal price)
    {
        var digits = Enumerable.Range(0, 12).Select(_ => Random.Shared.Next(10)).ToArray();
        var taxId = string.Concat(digits) + (11 - digits.Select((d, i) => d * (13 - i)).Sum() % 11) % 10;
        var customer = await client.PostAsJsonAsync("/api/v1/customers", new { name = "Approval test", taxId });
        customer.EnsureSuccessStatusCode();
        var customerId = (await customer.Content.ReadFromJsonAsync<IdDto>())!.Id;
        var draft = await client.PostAsJsonAsync("/api/v1/invoices", new
        {
            customerId,
            vatMode = "Exclusive",
            withholdingTaxRate = 0,
            lines = new object[] { new { description = "Service", unit = "job", quantity = 1, unitPrice = price } },
        });
        draft.EnsureSuccessStatusCode();
        var id = (await draft.Content.ReadFromJsonAsync<IdDto>())!.Id;
        (await client.PostAsync($"/api/v1/invoices/{id}/issue", null)).EnsureSuccessStatusCode();
        return id;
    }

    private sealed record IdDto(Guid Id);

    private sealed record ApprovalDto(Guid Id, string Status, string? ResultReference);
}
