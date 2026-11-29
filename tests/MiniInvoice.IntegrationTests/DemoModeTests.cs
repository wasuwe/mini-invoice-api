using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using MiniInvoice.Domain.Documents;
using MiniInvoice.IntegrationTests.Infrastructure;

namespace MiniInvoice.IntegrationTests;

/// <summary>
/// The same API in demo mode: SQLite file + in-memory audit log, no Docker needed.
/// Proves the demo on Vercel behaves like the real thing, including numbering under concurrency.
/// </summary>
public class DemoApiFactory : WebApplicationFactory<Program>
{
    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"mini-invoice-demo-test-{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Production");
        builder.UseSetting("DemoMode:Enabled", "true");
        builder.UseSetting("DemoMode:DatabasePath", _databasePath);

        // Force the per-instance SQLite store even if the machine has a Postgres URL configured.
        builder.UseSetting("DATABASE_URL", "");
        builder.UseSetting("ConnectionStrings:Postgres", "");
        builder.UseSetting("Swagger:Enabled", "true");
        builder.UseTestSigningKey();

        // These tests create many records quickly; RateLimitTests covers the limiter.
        builder.UseSetting("RateLimiting:Enabled", "false");
        ConfigureMore(builder);
    }

    protected virtual void ConfigureMore(IWebHostBuilder builder)
    {
    }

    /// <summary>Every client signs in as Admin; tests about roles switch with SignInAs/Anonymous.</summary>
    protected override void ConfigureClient(HttpClient client)
    {
        base.ConfigureClient(client);
        client.SignInAs(Services);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); // release the file before deleting it
        File.Delete(_databasePath);
    }
}

/// <summary>The demo on per-instance SQLite (no Docker needed).</summary>
public class SqliteDemoModeTests(DemoApiFactory factory) : DemoModeTests<DemoApiFactory>(factory);

/// <summary>The demo on a shared Postgres database (what the Vercel demo uses with Neon).</summary>
public class PostgresDemoModeTests(PostgresDemoFactory factory) : DemoModeTests<PostgresDemoFactory>(factory);

/// <summary>Full demo flow; runs once per store via the classes above.</summary>
public abstract class DemoModeTests<TFactory>(TFactory factory) : IClassFixture<TFactory>
    where TFactory : WebApplicationFactory<Program>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Starts_with_sample_data_and_needs_no_external_databases()
    {
        (await _client.GetAsync("/health/ready")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await _client.GetAsync("/swagger/v1/swagger.json")).StatusCode.Should().Be(HttpStatusCode.OK);

        var customers = await _client.GetFromJsonAsync<PageDto<CustomerDto>>("/api/v1/customers?search=สยามเทค", Json);
        customers!.TotalCount.Should().Be(2);

        var invoices = await _client.GetFromJsonAsync<PageDto<SummaryDto>>("/api/v1/invoices?pageSize=100", Json);
        invoices!.Items.Select(i => i.Status).Should().Contain(["Draft", "Issued", "Paid", "Void"]);
        invoices.Items.Select(i => i.CreatedAt).Should().BeInDescendingOrder("newest first must work on SQLite too");
    }

    [Fact]
    public async Task Root_serves_the_demo_page_and_its_assets()
    {
        var page = await _client.GetAsync("/");

        page.StatusCode.Should().Be(HttpStatusCode.OK);
        page.Content.Headers.ContentType!.MediaType.Should().Be("text/html");
        (await page.Content.ReadAsStringAsync()).Should().Contain("Mini Invoice").And.Contain("app.js");
        (await _client.GetAsync("/app.js")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await _client.GetAsync("/app.css")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Full_flow_issue_pay_replay_and_audit()
    {
        var customerId = await CreateCustomerAsync();
        var draftId = await CreateDraftAsync(customerId, 1000m);

        var issue = await _client.PostAsync($"/api/v1/invoices/{draftId}/issue", null);
        issue.StatusCode.Should().Be(HttpStatusCode.OK);
        var issued = await issue.Content.ReadFromJsonAsync<InvoiceDto>(Json);
        issued!.DocumentNumber.Should().MatchRegex($@"^INV-{DocumentNumbers.PeriodOf(DateTimeOffset.UtcNow)}-\d{{4}}$");
        issued.AmountDue.Should().Be(1070m);

        var key = Guid.NewGuid().ToString();
        var first = await PayAsync(draftId, key, 1070m);
        var retry = await PayAsync(draftId, key, 1070m);
        first.StatusCode.Should().Be(HttpStatusCode.Created, await first.Content.ReadAsStringAsync());
        retry.Headers.GetValues("Idempotent-Replayed").Should().Equal("true");
        (await PayAsync(draftId, key, 1m)).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        var invoice = await _client.GetFromJsonAsync<InvoiceDto>($"/api/v1/invoices/{draftId}", Json);
        invoice!.Status.Should().Be("Paid");
        invoice.Balance.Should().Be(0m);

        var audit = await _client.GetFromJsonAsync<PageDto<AuditDto>>($"/api/v1/invoices/{draftId}/audit", Json);
        audit!.Items.Select(a => a.Action).Should().Equal("DraftCreated", "Issued", "PaymentRecorded");

        (await _client.DeleteAsync($"/api/v1/customers/{customerId}")).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Concurrent_issues_get_unique_consecutive_numbers()
    {
        const int count = 15;
        var customerId = await CreateCustomerAsync();
        var drafts = new List<Guid>();
        for (var i = 0; i < count; i++)
        {
            drafts.Add(await CreateDraftAsync(customerId, 100m));
        }

        var responses = await Task.WhenAll(drafts.Select(id => _client.PostAsync($"/api/v1/invoices/{id}/issue", null)));

        responses.Should().OnlyContain(r => r.StatusCode == HttpStatusCode.OK);
        var numbers = (await Task.WhenAll(responses.Select(async r => (await r.Content.ReadFromJsonAsync<InvoiceDto>(Json))!.DocumentNumber!)))
            .Select(n => int.Parse(n.Split('-')[^1], CultureInfo.InvariantCulture))
            .Order()
            .ToList();
        numbers.Should().Equal(Enumerable.Range(numbers[0], count));
    }

    [Fact]
    public async Task Concurrent_payments_with_the_same_key_record_one_payment()
    {
        var customerId = await CreateCustomerAsync();
        var invoiceId = await CreateDraftAsync(customerId, 1000m);
        (await _client.PostAsync($"/api/v1/invoices/{invoiceId}/issue", null)).EnsureSuccessStatusCode();
        var key = Guid.NewGuid().ToString();

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => PayAsync(invoiceId, key, 100m)));

        responses.Should().OnlyContain(r => r.StatusCode == HttpStatusCode.Created);
        var payments = await _client.GetFromJsonAsync<PageDto<PaymentDto>>($"/api/v1/invoices/{invoiceId}/payments", Json);
        payments!.TotalCount.Should().Be(1);
        (await _client.GetFromJsonAsync<InvoiceDto>($"/api/v1/invoices/{invoiceId}", Json))!.AmountPaid.Should().Be(100m);
    }

    [Fact]
    public async Task Dashboard_and_customer_statement_add_up()
    {
        var dashboard = await _client.GetFromJsonAsync<JsonElement>("/api/v1/dashboard", Json);
        var outstanding = dashboard.GetProperty("outstanding").GetProperty("amount").GetDecimal();
        var agingTotal = dashboard.GetProperty("aging").EnumerateArray().Sum(b => b.GetProperty("amount").GetDecimal());
        outstanding.Should().BeGreaterThan(0, "the sample data has open invoices");
        agingTotal.Should().Be(outstanding);
        dashboard.GetProperty("monthlySales").GetArrayLength().Should().Be(6);

        // Sample customer นายสมชาย: one invoice of 26,536.00, 10,000.00 paid.
        var somchai = (await _client.GetFromJsonAsync<JsonElement>("/api/v1/customers?search=3100100012349", Json))
            .GetProperty("items")[0].GetProperty("id").GetGuid();
        var statement = await _client.GetFromJsonAsync<JsonElement>($"/api/v1/customers/{somchai}/statement", Json);
        statement.GetProperty("closingBalance").GetDecimal().Should().Be(16536m);
        statement.GetProperty("lines").EnumerateArray().Select(l => l.GetProperty("type").GetString())
            .Should().Equal("Invoice", "Payment");
    }

    [Fact]
    public async Task Concurrent_payments_with_different_keys_never_overpay()
    {
        var customerId = await CreateCustomerAsync();
        var invoiceId = await CreateDraftAsync(customerId, 1000m); // 1,070.00 due
        (await _client.PostAsync($"/api/v1/invoices/{invoiceId}/issue", null)).EnsureSuccessStatusCode();

        // Each fits the balance alone; all five would pay 1,500.
        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => PayAsync(invoiceId, Guid.NewGuid().ToString(), 300m)));

        var created = responses.Count(r => r.StatusCode == HttpStatusCode.Created);
        created.Should().BeInRange(1, 3);
        var invoice = await _client.GetFromJsonAsync<InvoiceDto>($"/api/v1/invoices/{invoiceId}", Json);
        invoice!.AmountPaid.Should().Be(300m * created).And.BeLessThanOrEqualTo(1070m);
    }

    private Task<HttpResponseMessage> PayAsync(Guid invoiceId, string key, decimal amount)
    {
        var today = DateOnly.FromDateTime(DocumentNumbers.ToThaiTime(DateTimeOffset.UtcNow).DateTime).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/invoices/{invoiceId}/payments")
        {
            Content = JsonContent.Create(new { amount, paidOn = today, method = "BankTransfer" }),
        };
        request.Headers.Add("Idempotency-Key", key);
        return _client.SendAsync(request);
    }

    private async Task<Guid> CreateCustomerAsync()
    {
        var digits = Enumerable.Range(0, 12).Select(_ => Random.Shared.Next(10)).ToArray();
        var taxId = string.Concat(digits) + (11 - digits.Select((d, i) => d * (13 - i)).Sum() % 11) % 10;
        var response = await _client.PostAsJsonAsync("/api/v1/customers", new { name = "ลูกค้าทดสอบ demo", taxId });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<IdDto>())!.Id;
    }

    private async Task<Guid> CreateDraftAsync(Guid customerId, decimal price)
    {
        var response = await _client.PostAsJsonAsync("/api/v1/invoices", new
        {
            customerId,
            vatMode = "Exclusive",
            withholdingTaxRate = 0,
            lines = new object[] { new { description = "ค่าบริการ", unit = "งาน", quantity = 1, unitPrice = price } },
        });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<IdDto>())!.Id;
    }

    private sealed record IdDto(Guid Id);

    private sealed record CustomerDto(Guid Id, string Name);

    private sealed record SummaryDto(Guid Id, string Status, DateTimeOffset CreatedAt);

    private sealed record InvoiceDto(Guid Id, string Status, string? DocumentNumber, decimal AmountDue, decimal AmountPaid, decimal Balance);

    private sealed record PaymentDto(Guid Id, string ReceiptNumber);

    private sealed record AuditDto(string Action);

    private sealed record PageDto<T>(IReadOnlyList<T> Items, int TotalCount);
}
