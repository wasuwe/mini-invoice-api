using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniInvoice.Domain.Documents;
using MiniInvoice.Infrastructure.Persistence;
using MiniInvoice.IntegrationTests.Infrastructure;

namespace MiniInvoice.IntegrationTests;

/// <summary>
/// Issuing and document numbering against real SQL Server. Tests in this collection run one at a
/// time, so within a test the invoice sequence for the current month is only advanced by that test.
/// </summary>
[Collection(ApiCollection.Name)]
public class InvoiceIssuingTests(ApiFactory factory)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Issue_assigns_number_for_the_thai_month_and_locks_the_invoice()
    {
        var customerId = await CreateCustomerAsync();
        var draftId = await CreateDraftAsync(customerId);

        var response = await _client.PostAsync($"/api/v1/invoices/{draftId}/issue", null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var issued = await response.Content.ReadFromJsonAsync<IssuedDto>(Json);
        issued!.Status.Should().Be("Issued");
        issued.DocumentNumber.Should().MatchRegex($@"^INV-{DocumentNumbers.PeriodOf(DateTimeOffset.UtcNow)}-\d{{4,}}$");
        issued.IssueDate.Should().Be(DateOnly.FromDateTime(DocumentNumbers.ToThaiTime(DateTimeOffset.UtcNow).DateTime));

        (await _client.PostAsync($"/api/v1/invoices/{draftId}/issue", null)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await _client.DeleteAsync($"/api/v1/invoices/{draftId}")).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await _client.PutAsJsonAsync($"/api/v1/invoices/{draftId}", DraftBody(customerId))).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Concurrent_issues_get_unique_consecutive_numbers()
    {
        const int count = 25;
        var customerId = await CreateCustomerAsync();
        var draftIds = new List<Guid>();
        for (var i = 0; i < count; i++)
        {
            draftIds.Add(await CreateDraftAsync(customerId));
        }

        // Fire every issue request at once; each runs in its own transaction on its own connection.
        var responses = await Task.WhenAll(draftIds.Select(id => _client.PostAsync($"/api/v1/invoices/{id}/issue", null)));

        responses.Should().OnlyContain(r => r.StatusCode == HttpStatusCode.OK);
        var numbers = await Task.WhenAll(responses.Select(async r => (await r.Content.ReadFromJsonAsync<IssuedDto>(Json))!.DocumentNumber!));
        var running = numbers.Select(RunningNumber).Order().ToList();

        running.Should().OnlyHaveUniqueItems();
        running.Should().Equal(Enumerable.Range(running[0], count), "numbers must not skip");
        (await LastNumberInDatabaseAsync()).Should().Be(running[^1]);
    }

    [Fact]
    public async Task Racing_issues_of_the_same_draft_issue_it_once_and_leave_no_gap()
    {
        var customerId = await CreateCustomerAsync();
        var draftId = await CreateDraftAsync(customerId);
        var nextDraftId = await CreateDraftAsync(customerId);

        var responses = await Task.WhenAll(
            Enumerable.Range(0, 10).Select(_ => _client.PostAsync($"/api/v1/invoices/{draftId}/issue", null)));

        responses.Count(r => r.StatusCode == HttpStatusCode.OK).Should().Be(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).Should().Be(9);

        var winner = await responses.Single(r => r.IsSuccessStatusCode).Content.ReadFromJsonAsync<IssuedDto>(Json);

        // The losers took a number inside their transaction and then rolled back, which hands it
        // back: the next invoice must continue directly after the winner.
        var next = await (await _client.PostAsync($"/api/v1/invoices/{nextDraftId}/issue", null))
            .Content.ReadFromJsonAsync<IssuedDto>(Json);
        RunningNumber(next!.DocumentNumber!).Should().Be(RunningNumber(winner!.DocumentNumber!) + 1);
    }

    [Fact]
    public async Task Issued_invoices_are_found_by_document_number()
    {
        var customerId = await CreateCustomerAsync();
        var draftId = await CreateDraftAsync(customerId);
        var issued = await (await _client.PostAsync($"/api/v1/invoices/{draftId}/issue", null))
            .Content.ReadFromJsonAsync<IssuedDto>(Json);

        var page = await _client.GetFromJsonAsync<PageDto>($"/api/v1/invoices?search={issued!.DocumentNumber}", Json);

        page!.Items.Should().ContainSingle().Which.Id.Should().Be(draftId);
    }

    private static int RunningNumber(string documentNumber) => int.Parse(documentNumber.Split('-')[^1]);

    private async Task<int> LastNumberInDatabaseAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var period = DocumentNumbers.PeriodOf(DateTimeOffset.UtcNow);
        return await db.DocumentSequences
            .Where(s => s.DocumentType == DocumentType.Invoice && s.Period == period)
            .Select(s => s.LastNumber)
            .SingleAsync();
    }

    private async Task<Guid> CreateCustomerAsync()
    {
        var response = await _client.PostAsJsonAsync("/api/v1/customers", new { name = "Issuing test", taxId = RandomTaxId() });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<IdDto>())!.Id;
    }

    private async Task<Guid> CreateDraftAsync(Guid customerId)
    {
        var response = await _client.PostAsJsonAsync("/api/v1/invoices", DraftBody(customerId));
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<IdDto>())!.Id;
    }

    private static object DraftBody(Guid customerId) => new
    {
        customerId,
        vatMode = "Exclusive",
        withholdingTaxRate = 0,
        lines = new object[] { new { description = "Service fee", unit = "job", quantity = 1, unitPrice = 1000m } },
    };

    private static string RandomTaxId()
    {
        var digits = Enumerable.Range(0, 12).Select(_ => Random.Shared.Next(10)).ToArray();
        var sum = digits.Select((d, i) => d * (13 - i)).Sum();
        return string.Concat(digits) + (11 - sum % 11) % 10;
    }

    private sealed record IdDto(Guid Id);

    private sealed record IssuedDto(Guid Id, string Status, string? DocumentNumber, DateOnly? IssueDate);

    private sealed record PageDto(IReadOnlyList<IdDto> Items);
}
