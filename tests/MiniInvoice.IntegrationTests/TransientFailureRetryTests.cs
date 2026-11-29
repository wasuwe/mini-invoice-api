using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniInvoice.Domain.Documents;
using MiniInvoice.Domain.Invoices;
using MiniInvoice.Infrastructure.Persistence;
using MiniInvoice.IntegrationTests.Infrastructure;

namespace MiniInvoice.IntegrationTests;

/// <summary>
/// A transient failure in the middle of a numbering transaction (as when Azure SQL resumes from
/// auto-pause) must be retried as a whole: the request succeeds, nothing is recorded twice and
/// no number is skipped.
/// </summary>
[Collection(ApiCollection.Name)]
public class TransientFailureRetryTests(ApiFactory factory)
{
    private const string SequenceSql = "MERGE [DocumentSequence]";

    private readonly HttpClient _client = factory.CreateClient();

    /// <param name="failingSql">
    /// Where the first attempt dies: while taking the number (before the invoice changes) or while
    /// saving the issued invoice (after it changed in memory).
    /// </param>
    [Theory]
    [InlineData(SequenceSql)]
    [InlineData("UPDATE [Invoice]")]
    public async Task Issue_retries_after_a_transient_failure_without_skipping_a_number(string failingSql)
    {
        var customerId = await CreateCustomerAsync();
        var before = await IssueAsync(await CreateDraftAsync(customerId));
        var draftId = await CreateDraftAsync(customerId);
        var failuresBefore = factory.Faults.Failures;

        factory.Faults.FailNext(failingSql);
        var response = await _client.PostAsync($"/api/v1/invoices/{draftId}/issue", null);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        factory.Faults.Failures.Should().Be(failuresBefore + 1, "the first attempt must really have failed");
        var issued = await response.Content.ReadFromJsonAsync<NumberDto>();
        RunningNumber(issued!.DocumentNumber!).Should().Be(RunningNumber(before) + 1);

        // The response is not enough: the database must hold the same result.
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stored = await db.Invoices.AsNoTracking().SingleAsync(i => i.Id == draftId);
        stored.Status.Should().Be(InvoiceStatus.Issued);
        stored.DocumentNumber.Should().Be(issued.DocumentNumber);
    }

    [Theory]
    [InlineData(SequenceSql)]
    [InlineData("UPDATE [Invoice]")]
    public async Task Payment_retries_after_a_transient_failure_and_is_recorded_once(string failingSql)
    {
        var customerId = await CreateCustomerAsync();
        var invoiceId = await CreateDraftAsync(customerId);
        await IssueAsync(invoiceId);
        var failuresBefore = factory.Faults.Failures;

        factory.Faults.FailNext(failingSql);
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/invoices/{invoiceId}/payments")
        {
            Content = JsonContent.Create(new { amount = 100m, paidOn = Today(), method = "Cash" }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var response = await _client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        factory.Faults.Failures.Should().Be(failuresBefore + 1);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.Payments.CountAsync(p => p.InvoiceId == invoiceId)).Should().Be(1);
        (await db.Invoices.SingleAsync(i => i.Id == invoiceId)).AmountPaid.Should().Be(100m, "the payment must not be applied twice");
    }

    private static string Today() =>
        DateOnly.FromDateTime(DocumentNumbers.ToThaiTime(DateTimeOffset.UtcNow).DateTime).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static int RunningNumber(string documentNumber) => int.Parse(documentNumber.Split('-')[^1], CultureInfo.InvariantCulture);

    private async Task<string> IssueAsync(Guid draftId)
    {
        var response = await _client.PostAsync($"/api/v1/invoices/{draftId}/issue", null);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<NumberDto>())!.DocumentNumber!;
    }

    private async Task<Guid> CreateCustomerAsync()
    {
        var digits = Enumerable.Range(0, 12).Select(_ => Random.Shared.Next(10)).ToArray();
        var taxId = string.Concat(digits) + (11 - digits.Select((d, i) => d * (13 - i)).Sum() % 11) % 10;
        var response = await _client.PostAsJsonAsync("/api/v1/customers", new { name = "Retry test", taxId });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<IdDto>())!.Id;
    }

    private async Task<Guid> CreateDraftAsync(Guid customerId)
    {
        var response = await _client.PostAsJsonAsync("/api/v1/invoices", new
        {
            customerId,
            vatMode = "Exclusive",
            withholdingTaxRate = 0,
            lines = new object[] { new { description = "Fee", unit = "job", quantity = 1, unitPrice = 1000m } },
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<IdDto>())!.Id;
    }

    private sealed record IdDto(Guid Id);

    private sealed record NumberDto(Guid Id, string? DocumentNumber);
}
