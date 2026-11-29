using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MiniInvoice.Api.Extensions;

/// <summary>
/// Per-client fixed-window limits: a tight one for writes, a looser one for reads.
/// Configured under <c>RateLimiting</c>; on by default in demo mode, off otherwise.
/// </summary>
public static class RateLimitingExtensions
{
    public sealed class RateLimitingOptions
    {
        public const string SectionName = "RateLimiting";

        public bool? Enabled { get; set; }

        /// <summary>POST/PUT/PATCH/DELETE per client per minute.</summary>
        public int WritesPerMinute { get; set; } = 30;

        /// <summary>GET/HEAD per client per minute (PDF rendering is the expensive one).</summary>
        public int ReadsPerMinute { get; set; } = 300;
    }

    public static IServiceCollection AddAppRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection(RateLimitingOptions.SectionName).Get<RateLimitingOptions>() ?? new();
        var enabled = options.Enabled ?? configuration.GetValue<bool>("DemoMode:Enabled");
        if (!enabled)
        {
            return services;
        }

        services.AddRateLimiter(limiter =>
        {
            limiter.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http =>
            {
                var isRead = HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method);
                var permits = isRead ? options.ReadsPerMinute : options.WritesPerMinute;

                return RateLimitPartition.GetFixedWindowLimiter(
                    $"{(isRead ? "r" : "w")}:{ClientKey(http)}",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = permits,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                    });
            });

            limiter.OnRejected = async (context, ct) =>
            {
                var http = context.HttpContext;
                http.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    http.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
                }

                await http.RequestServices.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext
                {
                    HttpContext = http,
                    ProblemDetails = new ProblemDetails
                    {
                        Status = StatusCodes.Status429TooManyRequests,
                        Title = "Too many requests.",
                        Detail = "This public demo limits requests per client. Wait a moment and try again.",
                    },
                });
            };
        });

        services.AddSingleton(new RateLimitingMarker());
        return services;
    }

    public static IApplicationBuilder UseAppRateLimiting(this IApplicationBuilder app)
    {
        // Only added when AddAppRateLimiting registered the limiter.
        return app.ApplicationServices.GetService<RateLimitingMarker>() is null ? app : app.UseRateLimiter();
    }

    /// <summary>
    /// Client identity behind Vercel's proxy: x-real-ip, else the first x-forwarded-for hop,
    /// else the socket address. These headers can be forged when nothing in front sets them,
    /// which is why the limiter is only on by default for the Vercel demo.
    /// </summary>
    private static string ClientKey(HttpContext http)
    {
        var realIp = http.Request.Headers["x-real-ip"].ToString();
        if (!string.IsNullOrWhiteSpace(realIp))
        {
            return realIp.Trim();
        }

        var forwarded = http.Request.Headers["x-forwarded-for"].ToString();
        if (!string.IsNullOrWhiteSpace(forwarded))
        {
            return forwarded.Split(',')[0].Trim();
        }

        return http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    }

    private sealed class RateLimitingMarker;
}
