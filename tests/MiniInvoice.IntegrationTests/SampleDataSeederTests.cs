using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniInvoice.Api.Seeding;
using MiniInvoice.Domain.Invoices;
using MiniInvoice.Infrastructure.Persistence;
using MiniInvoice.IntegrationTests.Infrastructure;

namespace MiniInvoice.IntegrationTests;

[Collection(ApiCollection.Name)]
public class SampleDataSeederTests(ApiFactory factory)
{
    [Fact]
    public async Task Seeds_invoices_in_every_status_once()
    {
        var first = await RunSeederAsync();
        var second = await RunSeederAsync();

        first.Should().BeTrue();
        second.Should().BeFalse("the seeder must be safe to run on every start");

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var marker = await db.Customers.Where(c => c.TaxId == SampleDataSeeder.MarkerTaxId).Select(c => c.Id).ToListAsync();
        marker.Should().HaveCount(2, "head office and the Chiang Mai branch");

        var sampleCustomerIds = await db.Customers
            .Where(c => c.TaxId == SampleDataSeeder.MarkerTaxId || c.TaxId == "0105555123450" || c.TaxId == "3100100012349")
            .Select(c => c.Id).ToListAsync();
        var statuses = await db.Invoices.Where(i => sampleCustomerIds.Contains(i.CustomerId)).Select(i => i.Status).ToListAsync();

        statuses.Should().BeEquivalentTo(
            [InvoiceStatus.Draft, InvoiceStatus.Issued, InvoiceStatus.Paid, InvoiceStatus.Issued, InvoiceStatus.Void]);

        var partlyPaid = await db.Invoices.SingleAsync(i => sampleCustomerIds.Contains(i.CustomerId) && i.AmountPaid == 10_000m);
        partlyPaid.Balance.Should().BeGreaterThan(0);
    }

    private async Task<bool> RunSeederAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<SampleDataSeeder>().SeedAsync();
    }
}
