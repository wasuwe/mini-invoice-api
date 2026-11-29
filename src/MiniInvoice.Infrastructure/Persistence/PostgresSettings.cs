using Microsoft.Extensions.Configuration;
using Npgsql;

namespace MiniInvoice.Infrastructure.Persistence;

/// <summary>
/// Postgres connection for the shared demo database (e.g. Neon from the Vercel Marketplace).
/// Every API instance talks to the same database, so data is consistent however many
/// instances Vercel runs.
/// </summary>
public sealed record PostgresSettings(string ConnectionString, string InitConnectionString)
{
    /// <summary>
    /// <c>ConnectionStrings:Postgres</c> or <c>DATABASE_URL</c> (set by the Neon integration; usually the
    /// pooled endpoint). Schema setup uses <c>DATABASE_URL_UNPOOLED</c> when present, because its
    /// session-level advisory lock does not survive a transaction-mode pooler.
    /// </summary>
    public static PostgresSettings? FromConfiguration(IConfiguration configuration)
    {
        var main = FirstNonEmpty(configuration.GetConnectionString("Postgres"), configuration["DATABASE_URL"]);
        if (main is null)
        {
            return null;
        }

        var init = FirstNonEmpty(configuration.GetConnectionString("PostgresDirect"), configuration["DATABASE_URL_UNPOOLED"]) ?? main;
        return new PostgresSettings(ToNpgsql(main), ToNpgsql(init));
    }

    /// <summary>
    /// Accepts either an Npgsql connection string or a <c>postgres://</c> / <c>postgresql://</c> URL
    /// (the format hosted providers hand out) and returns an Npgsql connection string.
    /// </summary>
    public static string ToNpgsql(string value)
    {
        if (!value.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase)
            && !value.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
        {
            return value;
        }

        var uri = new Uri(value);
        var userInfo = uri.UserInfo.Split(':', 2);
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.IsDefaultPort || uri.Port <= 0 ? 5432 : uri.Port,
            Database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')),
            Username = Uri.UnescapeDataString(userInfo[0]),
            Password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : null,
        };

        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);
            var key = Uri.UnescapeDataString(parts[0]).ToLowerInvariant();
            var val = parts.Length > 1 ? Uri.UnescapeDataString(parts[1]) : "";
            switch (key)
            {
                case "sslmode":
                    builder.SslMode = Enum.Parse<SslMode>(val.Replace("-", ""), ignoreCase: true);
                    break;
                case "channel_binding":
                    builder.ChannelBinding = Enum.Parse<ChannelBinding>(val, ignoreCase: true);
                    break;
                // Other libpq options (e.g. connect_timeout) are not needed here and are ignored.
            }
        }

        return builder.ConnectionString;
    }

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
}
