using System.Net;
using System.Net.Http.Json;
using FluentAssertions;

namespace MiniInvoice.IntegrationTests;

public class CorrelationIdTests(DemoApiFactory factory) : IClassFixture<DemoApiFactory>
{
    [Fact]
    public async Task Caller_id_is_echoed_and_put_in_problem_details()
    {
        var client = factory.CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/invoices/{Guid.NewGuid()}");
        request.Headers.Add("X-Correlation-Id", "support-ticket-42");

        var response = await client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Headers.GetValues("X-Correlation-Id").Should().Equal("support-ticket-42");
        var problem = await response.Content.ReadFromJsonAsync<ProblemDto>();
        problem!.CorrelationId.Should().Be("support-ticket-42");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("bad id with spaces")]
    [InlineData("<script>")]
    public async Task Missing_or_unsafe_ids_are_replaced_by_a_generated_one(string? incoming)
    {
        var client = factory.CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        if (incoming is not null)
        {
            request.Headers.TryAddWithoutValidation("X-Correlation-Id", incoming);
        }

        var response = await client.SendAsync(request);

        var id = response.Headers.GetValues("X-Correlation-Id").Single();
        id.Should().NotBe(incoming).And.MatchRegex("^[a-f0-9]{32}$");
    }

    private sealed record ProblemDto(int Status, string CorrelationId);
}
