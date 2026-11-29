using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MiniInvoice.Application.Approvals;
using MiniInvoice.Application.Auth;
using MiniInvoice.Application.Common;
using MiniInvoice.Application.CreditNotes;
using MiniInvoice.Application.Customers;
using MiniInvoice.Application.Invoices;
using MiniInvoice.Application.Payments;
using MiniInvoice.Application.Products;
using MiniInvoice.Application.Settings;
using MiniInvoice.Infrastructure.Audit;
using MiniInvoice.Infrastructure.Documents;
using MiniInvoice.Infrastructure.Persistence;
using MiniInvoice.Infrastructure.Persistence.Repositories;
using MongoDB.Driver;

namespace MiniInvoice.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<ICustomerRepository, CustomerRepository>();
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<IInvoiceRepository, InvoiceRepository>();
        services.AddScoped<IDocumentNumberGenerator, DocumentNumberGenerator>();
        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<IIdempotencyStore, IdempotencyStore>();
        services.AddScoped<ICreditNoteRepository, CreditNoteRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<ICompanyProfileRepository, CompanyProfileRepository>();
        services.AddScoped<IApprovalRepository, ApprovalRepository>();

        // The API host replaces this with the signed-in user; elsewhere actions are by "system".
        services.TryAddScoped<ICurrentUser, SystemUser>();

        services.AddOptions<SellerOptions>().Bind(configuration.GetSection(SellerOptions.SectionName));
        services.AddSingleton<IInvoiceDocumentRenderer, QuestPdfInvoiceRenderer>();

        var demo = configuration.GetSection(DemoModeOptions.SectionName).Get<DemoModeOptions>() ?? new DemoModeOptions();
        services.AddSingleton(demo);
        services.AddSingleton(new DemoSignInOptions(demo.Enabled));

        // Maker-checker is on by default in the public demo, off unless configured elsewhere.
        services.AddSingleton(new ApprovalPolicy(
            configuration.GetValue<bool?>("Approvals:Enabled") ?? demo.Enabled,
            configuration.GetValue<decimal?>("Approvals:CreditNoteLimit") ?? 10_000m));

        if (demo.Enabled && PostgresSettings.FromConfiguration(configuration) is { } postgres)
        {
            AddSharedDemoStores(services, postgres);
        }
        else if (demo.Enabled)
        {
            AddDemoStores(services, demo);
        }
        else
        {
            AddProductionStores(services, configuration);
        }

        return services;
    }

    /// <summary>
    /// Demo on a shared Postgres database: consistent across every instance the host runs.
    /// Audit entries live in the outbox table, as in the SQLite demo.
    /// </summary>
    private static void AddSharedDemoStores(IServiceCollection services, PostgresSettings postgres)
    {
        services.AddSingleton(postgres);
        services.AddDbContext<AppDbContext>(options => options.UseNpgsql(
            postgres.ConnectionString,
            npgsql => npgsql
                // Serverless Postgres (Neon) may need a moment to wake up from scale-to-zero.
                .EnableRetryOnFailure(maxRetryCount: 6, maxRetryDelay: TimeSpan.FromSeconds(10), errorCodesToAdd: null)));
        services.AddScoped<IAuditLog>(sp => new OutboxAuditLog(sp.GetRequiredService<AppDbContext>(), sp.GetRequiredService<ICurrentUser>()));
    }

    /// <summary>SQLite file per instance: no external services, but each instance has its own data.</summary>
    private static void AddDemoStores(IServiceCollection services, DemoModeOptions demo)
    {
        // Default Timeout is also the SQLite busy timeout, so concurrent writers wait instead of failing.
        services.AddDbContext<AppDbContext>(options =>
            options.UseSqlite($"Data Source={demo.ResolveDatabasePath()};Default Timeout=30"));
        // The outbox table doubles as the audit store: no MongoDB in demo mode.
        services.AddScoped<IAuditLog>(sp => new OutboxAuditLog(sp.GetRequiredService<AppDbContext>(), sp.GetRequiredService<ICurrentUser>()));
    }

    /// <summary>SQL Server + MongoDB.</summary>
    private static void AddProductionStores(IServiceCollection services, IConfiguration configuration)
    {
        // Empty counts as missing: appsettings.json ships "" so a forgotten environment variable
        // (e.g. on Vercel) fails here with a clear message instead of later inside a health check.
        var sqlConnectionString = configuration.GetConnectionString("SqlServer");
        if (string.IsNullOrWhiteSpace(sqlConnectionString))
        {
            throw new InvalidOperationException(
                "Connection string 'SqlServer' is not configured. Set ConnectionStrings__SqlServer.");
        }

        services.AddDbContext<AppDbContext>(options => options.UseSqlServer(
            sqlConnectionString,
            sql => sql
                .MigrationsAssembly(typeof(AppDbContext).Assembly.FullName)
                // Retries transient errors such as Azure SQL serverless resuming from auto-pause
                // (error 40613), which can take up to about a minute.
                .EnableRetryOnFailure(maxRetryCount: 6, maxRetryDelay: TimeSpan.FromSeconds(20), errorNumbersToAdd: null)));

        // Audit entries are saved to the SQL outbox with each change and copied to MongoDB in the background.
        services.AddScoped<MongoAuditStore>();
        services.AddScoped<IAuditLog>(sp => new OutboxAuditLog(
            sp.GetRequiredService<AppDbContext>(), sp.GetRequiredService<ICurrentUser>(), sp.GetRequiredService<MongoAuditStore>()));
        services.AddHostedService<OutboxDispatcher>();

        services.AddOptions<MongoOptions>()
            .Bind(configuration.GetSection(MongoOptions.SectionName))
            .Validate(o => !string.IsNullOrWhiteSpace(o.ConnectionString), "Mongo:ConnectionString is not configured.")
            .ValidateOnStart();

        // MongoClient is thread-safe and holds the connection pool, so a single instance is shared.
        services.AddSingleton<IMongoClient>(sp =>
            new MongoClient(sp.GetRequiredService<IOptions<MongoOptions>>().Value.ConnectionString));
        services.AddSingleton(sp =>
            sp.GetRequiredService<IMongoClient>()
              .GetDatabase(sp.GetRequiredService<IOptions<MongoOptions>>().Value.Database));
    }
}
