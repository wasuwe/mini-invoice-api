using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniInvoice.Infrastructure.Persistence;
using Testcontainers.MongoDb;
using Testcontainers.MsSql;

namespace MiniInvoice.IntegrationTests.Infrastructure;

/// <summary>
/// Boots the real API against throwaway SQL Server and MongoDB containers.
/// Shared by every test in <see cref="ApiCollection"/> so containers start once per run.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly MsSqlContainer _sql = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest")
        .Build();

    private readonly MongoDbContainer _mongo = new MongoDbBuilder("mongo:7")
        .Build();

    /// <summary>Lets a test inject one transient SQL failure; inactive until armed.</summary>
    public FailOnceInterceptor Faults { get; } = new();

    public async Task InitializeAsync()
    {
        await Task.WhenAll(_sql.StartAsync(), _mongo.StartAsync());
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:SqlServer", _sql.GetConnectionString());
        builder.UseSetting("Mongo:ConnectionString", _mongo.GetConnectionString());
        builder.UseSetting("Mongo:Database", "mini_invoice_tests");
        builder.UseSetting("Database:ApplyMigrationsOnStartup", "true");
        builder.UseSetting("Database:SeedSampleData", "false");
        builder.ConfigureTestServices(services =>
            services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(Faults)));
    }

    /// <summary>Every client signs in as Admin; tests about roles switch with SignInAs/Anonymous.</summary>
    protected override void ConfigureClient(HttpClient client)
    {
        base.ConfigureClient(client);
        client.SignInAs(Services);
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        await Task.WhenAll(_sql.DisposeAsync().AsTask(), _mongo.DisposeAsync().AsTask());
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "Api";
}
