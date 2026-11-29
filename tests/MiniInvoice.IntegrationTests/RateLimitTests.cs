using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;

namespace MiniInvoice.IntegrationTests;

/// <summary>Demo mode with the limiter on and tiny limits.</summary>
public sealed class RateLimitedDemoFactory : DemoApiFactory
{
    protected override void ConfigureMore(IWebHostBuilder builder)
    {
        builder.UseSetting("RateLimiting:Enabled", "true");
        builder.UseSetting("RateLimiting:WritesPerMinute", "3");
        builder.UseSetting("RateLimiting:ReadsPerMinute", "5");
    }
}

public class RateLimitTests(RateLimitedDemoFactory factory) : IClassFixture<RateLimitedDemoFactory>
{
    [Fact]
    public async Task Writes_over_the_limit_get_429_with_retry_after_per_client()
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("x-real-ip", "203.0.113.10");

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 4; i++)
        {
            // Invalid body on purpose: the limiter runs before validation, so no data is created.
            statuses.Add((await client.PostAsJsonAsync("/api/v1/customers", new { name = "" })).StatusCode);
        }

        statuses.Take(3).Should().OnlyContain(s => s == HttpStatusCode.BadRequest);
        var limited = await client.PostAsJsonAsync("/api/v1/customers", new { name = "" });
        limited.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        limited.Headers.RetryAfter.Should().NotBeNull();
        limited.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");

        // Another client has its own budget.
        var other = factory.CreateClient();
        other.DefaultRequestHeaders.Add("x-real-ip", "203.0.113.20");
        (await other.PostAsJsonAsync("/api/v1/customers", new { name = "" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Reads_have_their_own_larger_budget()
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("x-forwarded-for", "198.51.100.7, 10.0.0.1");

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 6; i++)
        {
            statuses.Add((await client.GetAsync("/health/live")).StatusCode);
        }

        statuses.Take(5).Should().OnlyContain(s => s == HttpStatusCode.OK);
        statuses[5].Should().Be(HttpStatusCode.TooManyRequests);
    }
}
