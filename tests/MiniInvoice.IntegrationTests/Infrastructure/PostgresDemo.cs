using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.PostgreSql;

namespace MiniInvoice.IntegrationTests.Infrastructure;

/// <summary>Demo-mode host settings for a shared Postgres database.</summary>
internal static class PostgresDemoSettings
{
    public static void Apply(IWebHostBuilder builder, string connectionString)
    {
        builder.UseEnvironment("Production");
        builder.UseSetting("DemoMode:Enabled", "true");
        builder.UseSetting("ConnectionStrings:Postgres", connectionString);
        builder.UseSetting("DATABASE_URL", "");
        builder.UseSetting("Swagger:Enabled", "true");
        builder.UseSetting("RateLimiting:Enabled", "false");
        builder.UseTestSigningKey();
    }

    public static PostgreSqlContainer NewContainer() => new PostgreSqlBuilder("postgres:17-alpine").Build();
}

/// <summary>One demo API on its own throwaway Postgres container.</summary>
public sealed class PostgresDemoFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = PostgresDemoSettings.NewContainer();

    public Task InitializeAsync() => _postgres.StartAsync();

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        PostgresDemoSettings.Apply(builder, _postgres.GetConnectionString());

    /// <summary>Every client signs in as Admin; tests about roles switch with SignInAs/Anonymous.</summary>
    protected override void ConfigureClient(HttpClient client)
    {
        base.ConfigureClient(client);
        client.SignInAs(Services);
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
    }
}

/// <summary>A demo API host on a given database; several can share one, like Vercel instances.</summary>
/// <param name="withHistory">False imitates a release from before the sample history existed.</param>
public sealed class PostgresDemoHost(string connectionString, bool withHistory = true) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        PostgresDemoSettings.Apply(builder, connectionString);
        if (!withHistory)
        {
            // A plain clock cannot be set back, so the history seeder skips.
            builder.ConfigureTestServices(services => services.AddSingleton(TimeProvider.System));
        }
    }

    /// <summary>Every client signs in as Admin; tests about roles switch with SignInAs/Anonymous.</summary>
    protected override void ConfigureClient(HttpClient client)
    {
        base.ConfigureClient(client);
        client.SignInAs(Services);
    }
}

/// <summary>A Postgres container shared by the hosts in one test class.</summary>
public sealed class PostgresContainerFixture : IAsyncLifetime
{
    public PostgreSqlContainer Container { get; } = PostgresDemoSettings.NewContainer();

    public Task InitializeAsync() => Container.StartAsync();

    public Task DisposeAsync() => Container.DisposeAsync().AsTask();
}
