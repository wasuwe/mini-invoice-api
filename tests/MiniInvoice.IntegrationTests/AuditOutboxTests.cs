using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniInvoice.Infrastructure.Persistence;
using MiniInvoice.IntegrationTests.Infrastructure;
using MongoDB.Bson;
using MongoDB.Driver;

namespace MiniInvoice.IntegrationTests;

/// <summary>Audit entries go through the SQL outbox to MongoDB.</summary>
[Collection(ApiCollection.Name)]
public class AuditOutboxTests(ApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Entries_reach_mongodb_and_reads_never_show_duplicates()
    {
        var invoiceId = await CreateDraftAsync();
        (await _client.PostAsync($"/api/v1/invoices/{invoiceId}/issue", null)).EnsureSuccessStatusCode();

        // Visible immediately, whether or not the dispatcher has run yet.
        (await AuditActionsAsync(invoiceId)).Should().Equal("DraftCreated", "Issued");

        // The background dispatcher copies them to Mongo and marks them dispatched.
        var mongo = factory.Services.GetRequiredService<IMongoDatabase>().GetCollection<BsonDocument>("audit_log");
        var filter = Builders<BsonDocument>.Filter.Eq("entityId", invoiceId.ToString());
        await WaitUntilAsync(async () => await mongo.CountDocumentsAsync(filter) == 2);
        await WaitUntilAsync(async () => await PendingAsync(invoiceId) == 0);

        // Same trail after dispatch: Mongo and outbox are merged without double counting.
        (await AuditActionsAsync(invoiceId)).Should().Equal("DraftCreated", "Issued");
        (await mongo.Find(filter).ToListAsync()).Should().OnlyContain(d => d.Contains("messageId"));
    }

    [Fact]
    public async Task A_failed_transaction_leaves_no_audit_entry()
    {
        var invoiceId = await CreateDraftAsync();

        // Ten racing issues of one draft. The losers load it as a draft, issue it and record an
        // "Issued" entry, then fail on save (rowversion) and roll back: their entries must go too.
        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => _client.PostAsync($"/api/v1/invoices/{invoiceId}/issue", null)));
        responses.Count(r => r.StatusCode == HttpStatusCode.OK).Should().Be(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).Should().Be(9);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.AuditOutbox.CountAsync(m => m.EntityId == invoiceId.ToString() && m.Action == "Issued")).Should().Be(1);
    }

    private async Task<int> PendingAsync(Guid invoiceId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.AuditOutbox.CountAsync(m => m.EntityId == invoiceId.ToString() && m.DispatchedAt == null);
    }

    private async Task<string[]> AuditActionsAsync(Guid invoiceId)
    {
        var page = await _client.GetFromJsonAsync<PageDto>($"/api/v1/invoices/{invoiceId}/audit");
        return page!.Items.Select(i => i.Action).ToArray();
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!await condition())
        {
            DateTime.UtcNow.Should().BeBefore(deadline, "the outbox dispatcher should catch up within seconds");
            await Task.Delay(200);
        }
    }

    private async Task<Guid> CreateDraftAsync()
    {
        var digits = Enumerable.Range(0, 12).Select(_ => Random.Shared.Next(10)).ToArray();
        var taxId = string.Concat(digits) + (11 - digits.Select((d, i) => d * (13 - i)).Sum() % 11) % 10;
        var customer = await _client.PostAsJsonAsync("/api/v1/customers", new { name = "Outbox test", taxId });
        customer.EnsureSuccessStatusCode();
        var customerId = (await customer.Content.ReadFromJsonAsync<IdDto>())!.Id;

        var draft = await _client.PostAsJsonAsync("/api/v1/invoices", new
        {
            customerId,
            vatMode = "Exclusive",
            withholdingTaxRate = 0,
            lines = new object[] { new { description = "Service", unit = "job", quantity = 1, unitPrice = 100m } },
        });
        draft.EnsureSuccessStatusCode();
        return (await draft.Content.ReadFromJsonAsync<IdDto>())!.Id;
    }

    private sealed record IdDto(Guid Id);

    private sealed record AuditDto(string Action);

    private sealed record PageDto(IReadOnlyList<AuditDto> Items);
}
