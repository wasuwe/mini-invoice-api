using MiniInvoice.Api.Extensions;
using MiniInvoice.Api.Security;
using MiniInvoice.Api.Seeding;
using MiniInvoice.Application;
using MiniInvoice.Infrastructure;
using MiniInvoice.Infrastructure.Persistence;
using System.Text.Json.Serialization;
using Serilog;
using Serilog.Formatting.Compact;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console(new RenderedCompactJsonFormatter())
    // A plain logger, not CreateBootstrapLogger(): a bootstrap (reloadable) logger can be frozen
    // only once per process, which breaks when tests start several hosts in parallel. The host
    // builds its own configured logger below and replaces this one.
    .CreateLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    builder.Services.AddSerilog((services, logger) => logger
        .ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .WriteTo.Console(new RenderedCompactJsonFormatter()));

    builder.Services.AddControllers()
        .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
    builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
        context.ProblemDetails.Extensions["correlationId"] = context.HttpContext.TraceIdentifier);
    builder.Services.AddExceptionHandler<ProblemDetailsExceptionHandler>();
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(options =>
    {
        options.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.OpenApiSecurityScheme
        {
            Type = Microsoft.OpenApi.SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = "Sign in with POST /api/v1/auth/login (or /demo-login in the demo) and paste the accessToken.",
        });
        options.AddSecurityRequirement(document => new Microsoft.OpenApi.OpenApiSecurityRequirement
        {
            [new Microsoft.OpenApi.OpenApiSecuritySchemeReference("Bearer", document)] = [],
        });
        options.SwaggerDoc("v1", new()
        {
            Title = "Mini Invoice API",
            Version = "v1",
            Description = builder.Configuration.GetValue<bool>("DemoMode:Enabled")
                ? "Demo mode: sample data shared by every visitor. Do not enter real data."
                : null,
        });
    });

    builder.Services.AddApplication();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddAppHealthChecks(builder.Configuration);
    builder.Services.AddAppRateLimiting(builder.Configuration);
    builder.Services.AddAppAuthentication(builder.Configuration);
    builder.Services.AddScoped<SampleDataSeeder>();
    builder.Services.AddScoped<SampleHistorySeeder>();

    // The real clock, which the seeder alone may set back to create past months.
    builder.Services.AddSingleton<TimeProvider>(new SeedClock(TimeProvider.System));

    var app = builder.Build();

    // `--migrate [--seed]`: prepare the database (SQL migrations, Mongo index, optional sample
    // data) and exit without starting the web server. Used for hosts where every cold start
    // should not pay for a migration check, such as Vercel.
    var migrateOnly = args.Contains("--migrate");

    // Demo mode: the schema is built and sample data loaded on start (SQLite per instance, or a
    // shared Postgres database where one instance does it under a lock).
    var demoMode = app.Configuration.GetValue<bool>("DemoMode:Enabled");
    var migrate = migrateOnly || demoMode || app.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup");
    var seed = args.Contains("--seed") || demoMode || app.Configuration.GetValue<bool>("Database:SeedSampleData");

    if (migrate || seed)
    {
        await app.Services.PrepareDatabaseAsync(
            migrate,
            seed ? (services, ct) => services.SeedSampleDataAsync(ct) : null);
    }

    if (migrateOnly)
    {
        Log.Information("Database is up to date; exiting (--migrate)");
        return;
    }

    // First, so even errors and rejected requests carry the id.
    app.UseMiddleware<CorrelationIdMiddleware>();
    app.UseExceptionHandler();
    app.UseStatusCodePages();
    app.UseAppRateLimiting();
    app.UseSerilogRequestLogging();

    // Swagger is on in Development; a public demo can turn it on with Swagger__Enabled=true.
    if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Swagger:Enabled"))
    {
        app.UseSwagger();
        app.UseSwaggerUI(options => options.SwaggerEndpoint("/swagger/v1/swagger.json", "Mini Invoice API v1"));
    }

    // Demo UI (wwwroot/index.html) at "/".
    app.UseDefaultFiles();
    app.UseStaticFiles();

    app.UseAuthentication();
    app.UseAuthorization();

    app.MapControllers();
    app.MapAppHealthChecks();

    await app.RunAsync();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "Application terminated unexpectedly");
    throw;
}
finally
{
    await Log.CloseAndFlushAsync();
}
