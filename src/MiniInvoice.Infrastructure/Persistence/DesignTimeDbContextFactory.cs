using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MiniInvoice.Infrastructure.Persistence;

/// <summary>
/// Used only by <c>dotnet ef</c> (migrations add/script). Migrations are SQL Server migrations
/// and generating them needs the provider, not a database, so the app's startup (which refuses
/// to start without connection strings) is bypassed. Commands that touch a database, such as
/// <c>database update</c>, read <c>ConnectionStrings__SqlServer</c> from the environment.
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__SqlServer")
            ?? "Server=localhost;Database=MiniInvoice_DesignTime;Integrated Security=true;TrustServerCertificate=True";

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(connectionString, sql => sql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName))
            .Options;

        return new AppDbContext(options);
    }
}
