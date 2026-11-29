using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using MiniInvoice.IntegrationTests.Infrastructure;

namespace MiniInvoice.IntegrationTests;

[Collection(ApiCollection.Name)]
public class CustomerAndProductApiTests(ApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    // The containers are shared across tests, so each test uses its own tax ID / SKU.
    private static string UniqueSku() => "T-" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();

    [Fact]
    public async Task Customer_crud_round_trip()
    {
        var create = await _client.PostAsJsonAsync("/api/v1/customers", new
        {
            name = "Acme Co., Ltd.",
            taxId = "1234567890121",
            email = "billing@acme.example",
        });

        create.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await create.Content.ReadFromJsonAsync<CustomerDto>();
        created!.BranchCode.Should().Be("00000");
        create.Headers.Location!.AbsolutePath.Should().Be($"/api/v1/customers/{created.Id}");

        var update = await _client.PutAsJsonAsync($"/api/v1/customers/{created.Id}", new
        {
            name = "Acme Thailand",
            taxId = "1234567890121",
            branchCode = "00002",
        });
        update.StatusCode.Should().Be(HttpStatusCode.OK);
        (await update.Content.ReadFromJsonAsync<CustomerDto>())!.Name.Should().Be("Acme Thailand");

        (await _client.DeleteAsync($"/api/v1/customers/{created.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await _client.GetAsync($"/api/v1/customers/{created.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Invalid_customer_returns_validation_problem_details()
    {
        var response = await _client.PostAsJsonAsync("/api/v1/customers", new { name = "", taxId = "0105536000314" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        problem!.Errors.Keys.Should().Contain(["name", "taxId"]);
    }

    [Fact]
    public async Task Duplicate_customer_returns_409()
    {
        var body = new { name = "Dup Co.", taxId = "3100100012349", branchCode = "00000" };
        (await _client.PostAsJsonAsync("/api/v1/customers", body)).StatusCode.Should().Be(HttpStatusCode.Created);

        var second = await _client.PostAsJsonAsync("/api/v1/customers", body);

        second.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await second.Content.ReadFromJsonAsync<ProblemDetails>())!.Status.Should().Be(409);
    }

    [Fact]
    public async Task Unknown_product_returns_404_problem_details()
    {
        var response = await _client.GetAsync($"/api/v1/products/{Guid.NewGuid()}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
    }

    [Fact]
    public async Task Product_list_is_paged_and_searchable()
    {
        var prefix = UniqueSku();
        for (var i = 1; i <= 3; i++)
        {
            var created = await _client.PostAsJsonAsync("/api/v1/products", new
            {
                sku = $"{prefix}-{i}",
                name = $"Paging item {i}",
                unit = "ชิ้น",
                unitPrice = 100.25m * i,
            });
            created.StatusCode.Should().Be(HttpStatusCode.Created);
        }

        var page = await _client.GetFromJsonAsync<PageDto<ProductDto>>($"/api/v1/products?search={prefix}&page=2&pageSize=2");

        page!.TotalCount.Should().Be(3);
        page.TotalPages.Should().Be(2);
        page.Items.Should().ContainSingle().Which.Sku.Should().Be($"{prefix}-3");
        page.Items[0].UnitPrice.Should().Be(300.75m);
    }

    [Fact]
    public async Task Page_size_over_limit_is_rejected()
    {
        var response = await _client.GetAsync("/api/v1/products?pageSize=1000");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Duplicate_sku_differing_only_in_case_returns_409()
    {
        var sku = UniqueSku();
        (await _client.PostAsJsonAsync("/api/v1/products", new { sku, name = "A", unit = "ea", unitPrice = 1m }))
            .StatusCode.Should().Be(HttpStatusCode.Created);

        var second = await _client.PostAsJsonAsync(
            "/api/v1/products", new { sku = sku.ToLowerInvariant(), name = "B", unit = "ea", unitPrice = 1m });

        second.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    private sealed record CustomerDto(Guid Id, string Name, string TaxId, string BranchCode);

    private sealed record ProductDto(Guid Id, string Sku, string Name, decimal UnitPrice);

    private sealed record PageDto<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount, int TotalPages);
}
