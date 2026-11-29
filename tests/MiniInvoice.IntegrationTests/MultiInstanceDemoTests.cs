using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using MiniInvoice.Api.Seeding;
using MiniInvoice.Infrastructure.Persistence;
using MiniInvoice.IntegrationTests.Infrastructure;

namespace MiniInvoice.IntegrationTests;

/// <summary>
/// Regression test for the live-demo bug: Vercel runs several instances, and with a per-instance
/// SQLite file each had its own data (37 of 40 parallel reads returned 404). With a shared
/// Postgres database every instance must see the same data, and instances starting at the same
/// moment must set the database up exactly once.
/// </summary>
public class MultiInstanceDemoTests(PostgresContainerFixture postgres) : IClassFixture<PostgresContainerFixture>
{
    [Fact]
    public async Task Instances_started_together_seed_once_and_see_each_others_data()
    {
        var connectionString = postgres.Container.GetConnectionString();
        var hosts = Enumerable.Range(0, 3).Select(_ => new PostgresDemoHost(connectionString)).ToList();
        try
        {
            // Start all instances at once: each runs schema creation and seeding on startup.
            var clients = await Task.WhenAll(hosts.Select(h => Task.Run(h.CreateClient)));

            // Seeded exactly once: the marker customer exists at head office and one branch only.
            var marker = await clients[0].GetFromJsonAsync<PageDto>($"/api/v1/customers?search={SampleDataSeeder.MarkerTaxId}");
            marker!.TotalCount.Should().Be(2);
            var invoices = await clients[1].GetFromJsonAsync<PageDto>("/api/v1/invoices");
            invoices!.TotalCount.Should().Be(SampleInvoiceCount);

            // Write on one instance, read on the others.
            var digits = Enumerable.Range(0, 12).Select(_ => Random.Shared.Next(10)).ToArray();
            var taxId = string.Concat(digits) + (11 - digits.Select((d, i) => d * (13 - i)).Sum() % 11) % 10;
            var created = await clients[0].PostAsJsonAsync("/api/v1/customers", new { name = "สร้างที่เครื่อง A", taxId });
            created.StatusCode.Should().Be(HttpStatusCode.Created);
            var id = (await created.Content.ReadFromJsonAsync<IdDto>())!.Id;

            var reads = await Task.WhenAll(Enumerable.Range(0, 30).Select(i => clients[i % clients.Length].GetAsync($"/api/v1/customers/{id}")));
            reads.Should().OnlyContain(r => r.StatusCode == HttpStatusCode.OK, "every instance reads the same database");
        }
        finally
        {
            foreach (var host in hosts)
            {
                await host.DisposeAsync();
            }
        }
    }

    [Fact]
    public async Task Database_that_already_has_other_tables_still_gets_our_schema()
    {
        // Hosted Postgres often ships with tables of its own (Neon Auth creates a neon_auth schema);
        // EnsureCreated() would see "has tables" and skip creating ours.
        await using var container = PostgresDemoSettings.NewContainer();
        await container.StartAsync();
        var connectionString = container.GetConnectionString();
        await using (var connection = new Npgsql.NpgsqlConnection(connectionString))
        {
            await connection.OpenAsync();
            await using var create = new Npgsql.NpgsqlCommand("CREATE SCHEMA neon_auth; CREATE TABLE neon_auth.users_sync (id text primary key);", connection);
            await create.ExecuteNonQueryAsync();
        }

        await using var host = new PostgresDemoHost(connectionString);
        var client = host.CreateClient();

        var invoices = await client.GetFromJsonAsync<PageDto>("/api/v1/invoices");
        invoices!.TotalCount.Should().Be(SampleInvoiceCount, "the schema was created and seeded despite the foreign tables");
    }

    [Fact]
    public async Task Database_from_an_older_release_gets_the_new_tables_and_keeps_its_data()
    {
        // The live demo database was created before CompanyProfile/ApprovalRequest existed; a new
        // release must add them without touching what is already there.
        await using var container = PostgresDemoSettings.NewContainer();
        await container.StartAsync();
        var connectionString = container.GetConnectionString();
        await using (var first = new PostgresDemoHost(connectionString, withHistory: false))
        {
            (await first.CreateClient().GetFromJsonAsync<PageDto>("/api/v1/invoices"))!.TotalCount.Should().Be(CurrentMonthInvoices);
        }

        await using (var connection = new Npgsql.NpgsqlConnection(connectionString))
        {
            await connection.OpenAsync();
            await using var drop = new Npgsql.NpgsqlCommand("""DROP TABLE "ApprovalRequest"; DROP TABLE "CompanyProfile";""", connection);
            await drop.ExecuteNonQueryAsync();
        }

        await using var upgraded = new PostgresDemoHost(connectionString);
        var client = upgraded.CreateClient();

        (await client.GetFromJsonAsync<PageDto>("/api/v1/invoices"))!.TotalCount
            .Should().Be(SampleInvoiceCount, "existing data is kept and the earlier months are added");
        (await client.GetAsync("/api/v1/settings")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync("/api/v1/approvals")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData(
        "postgresql://neondb_owner:p%40ss@ep-cool-1.ap-southeast-1.aws.neon.tech/neondb?sslmode=require&channel_binding=require",
        "Host=ep-cool-1.ap-southeast-1.aws.neon.tech;Port=5432;Database=neondb;Username=neondb_owner;Password=p@ss;SSL Mode=Require;Channel Binding=Require")]
    [InlineData(
        "postgres://u:pw@localhost:6543/app",
        "Host=localhost;Port=6543;Database=app;Username=u;Password=pw")]
    [InlineData(
        "Host=already;Database=npgsql;Username=x",
        "Host=already;Database=npgsql;Username=x")]
    public void Database_urls_are_converted_to_npgsql_connection_strings(string input, string expected)
    {
        PostgresSettings.ToNpgsql(input).Should().Be(expected);
    }

    /// <summary>The current month's sample invoices plus the earlier months'.</summary>
    private const int CurrentMonthInvoices = 5;
    private const int SampleInvoiceCount = CurrentMonthInvoices + Api.Seeding.SampleHistorySeeder.InvoiceCount;

    private sealed record IdDto(Guid Id);

    private sealed record PageDto(int TotalCount);
}
