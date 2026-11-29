using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using MiniInvoice.Api.Seeding;
using MiniInvoice.Domain.Documents;
using MiniInvoice.IntegrationTests.Infrastructure;

namespace MiniInvoice.IntegrationTests;

public class SqliteSampleHistoryTests(DemoApiFactory factory) : SampleHistoryTests<DemoApiFactory>(factory);

public class PostgresSampleHistoryTests(PostgresDemoFactory factory) : SampleHistoryTests<PostgresDemoFactory>(factory);

/// <summary>The demo starts with five earlier months, so trends, aging and monthly reports have data.</summary>
public abstract class SampleHistoryTests<TFactory>(TFactory factory) : IClassFixture<TFactory>
    where TFactory : Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>
{
    [Fact]
    public async Task Every_earlier_month_has_sales_and_every_aging_bucket_has_invoices()
    {
        var client = factory.CreateClient();

        var dashboard = await client.GetFromJsonAsync<JsonElement>("/api/v1/dashboard");

        var months = dashboard.GetProperty("monthlySales").EnumerateArray().ToList();
        months.Should().HaveCount(6);
        months.Take(SampleHistorySeeder.Months).Should().OnlyContain(m => m.GetProperty("count").GetInt32() >= 4 && m.GetProperty("total").GetDecimal() > 0);
        months.Take(SampleHistorySeeder.Months).Sum(m => m.GetProperty("count").GetInt32()).Should().Be(SampleHistorySeeder.InvoiceCount);
        dashboard.GetProperty("aging").EnumerateArray()
            .Should().OnlyContain(b => b.GetProperty("count").GetInt32() > 0, "history leaves invoices current and 1-30, 31-60, 61-90 and 90+ days overdue");
    }

    [Fact]
    public async Task Documents_are_numbered_and_reported_in_their_own_month()
    {
        var client = factory.CreateClient();
        var fourMonthsAgo = DocumentNumbers.PeriodOf(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).AddMonths(-4));

        var report = await client.GetFromJsonAsync<JsonElement>($"/api/v1/reports/sales-tax?period={fourMonthsAgo}");

        var documents = report.EnumerateObject().Single(p => p.Value.ValueKind == JsonValueKind.Array).Value.EnumerateArray()
            .Select(l => l.GetProperty("documentNumber").GetString()!).ToList();
        documents.Should().Contain($"INV-{fourMonthsAgo}-0001").And.Contain($"CN-{fourMonthsAgo}-0001");
        documents.Should().OnlyContain(n => n.Contains($"-{fourMonthsAgo}-"));
    }

    [Fact]
    public async Task Runs_once()
    {
        await using var scope = factory.Services.CreateAsyncScope();

        (await scope.ServiceProvider.GetRequiredService<SampleHistorySeeder>().SeedAsync()).Should().BeFalse();
    }
}
