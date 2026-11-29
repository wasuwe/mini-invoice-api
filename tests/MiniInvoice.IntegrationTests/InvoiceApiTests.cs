using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using MiniInvoice.IntegrationTests.Infrastructure;

namespace MiniInvoice.IntegrationTests;

[Collection(ApiCollection.Name)]
public class InvoiceApiTests(ApiFactory factory)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Draft_round_trip_with_product_and_free_text_lines()
    {
        var customerId = await CreateCustomerAsync();
        var productId = await CreateProductAsync(100.25m);

        var create = await _client.PostAsJsonAsync("/api/v1/invoices", new
        {
            customerId,
            vatMode = "Exclusive",
            withholdingTaxRate = 3,
            dueDate = "2026-12-31",
            lines = new object[]
            {
                new { productId, quantity = 3, discount = 0.75m },
                new { description = "Installation", unit = "job", quantity = 1, unitPrice = 199.99m },
            },
        });

        create.StatusCode.Should().Be(HttpStatusCode.Created);
        var invoice = await create.Content.ReadFromJsonAsync<InvoiceDto>(Json);
        invoice!.Status.Should().Be("Draft");
        invoice.DocumentNumber.Should().BeNull();
        invoice.Lines.Should().HaveCount(2);
        invoice.Subtotal.Should().Be(499.99m);
        invoice.VatAmount.Should().Be(35.00m);
        invoice.Total.Should().Be(534.99m);
        invoice.WithholdingTaxAmount.Should().Be(15.00m);
        invoice.AmountDue.Should().Be(519.99m);

        // Reading back from SQL Server gives exactly the same money values.
        var fetched = await _client.GetFromJsonAsync<InvoiceDto>($"/api/v1/invoices/{invoice.Id}", Json);
        fetched.Should().BeEquivalentTo(invoice);

        var update = await _client.PutAsJsonAsync($"/api/v1/invoices/{invoice.Id}", new
        {
            customerId,
            vatMode = "Inclusive",
            withholdingTaxRate = 0,
            lines = new object[] { new { description = "Consulting", unit = "hour", quantity = 2, unitPrice = 535m } },
        });
        update.StatusCode.Should().Be(HttpStatusCode.OK);
        var updated = await update.Content.ReadFromJsonAsync<InvoiceDto>(Json);
        updated!.Lines.Should().ContainSingle();
        updated.VatableAmount.Should().Be(1000m);
        updated.VatAmount.Should().Be(70m);

        (await _client.DeleteAsync($"/api/v1/invoices/{invoice.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await _client.GetAsync($"/api/v1/invoices/{invoice.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Customer_and_product_on_an_invoice_cannot_be_deleted_but_can_be_deactivated()
    {
        var customerId = await CreateCustomerAsync();
        var productId = await CreateProductAsync(10m);
        await CreateDraftAsync(customerId, productId);

        var deleteCustomer = await _client.DeleteAsync($"/api/v1/customers/{customerId}");
        var deleteProduct = await _client.DeleteAsync($"/api/v1/products/{productId}");

        deleteCustomer.StatusCode.Should().Be(HttpStatusCode.Conflict);
        deleteProduct.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var deactivate = await _client.PostAsync($"/api/v1/customers/{customerId}/deactivate", null);
        deactivate.StatusCode.Should().Be(HttpStatusCode.OK);
        (await deactivate.Content.ReadFromJsonAsync<ActiveDto>())!.IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task Inactive_product_cannot_go_on_a_new_draft()
    {
        var customerId = await CreateCustomerAsync();
        var productId = await CreateProductAsync(10m);
        (await _client.PostAsync($"/api/v1/products/{productId}/deactivate", null)).EnsureSuccessStatusCode();

        var response = await _client.PostAsJsonAsync("/api/v1/invoices", new
        {
            customerId,
            vatMode = "Exclusive",
            withholdingTaxRate = 0,
            lines = new object[] { new { productId, quantity = 1 } },
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        problem!.Errors.Keys.Should().Contain("lines[0].productId");
    }

    [Fact]
    public async Task Invalid_draft_reports_nested_line_errors()
    {
        var customerId = await CreateCustomerAsync();

        var response = await _client.PostAsJsonAsync("/api/v1/invoices", new
        {
            customerId,
            vatMode = "Exclusive",
            withholdingTaxRate = 4,
            lines = new object[] { new { quantity = 0 } },
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        problem!.Errors.Keys.Should().Contain(
            ["withholdingTaxRate", "lines[0].quantity", "lines[0].description", "lines[0].unit", "lines[0].unitPrice"]);
    }

    [Fact]
    public async Task Unused_customer_can_still_be_deleted()
    {
        var customerId = await CreateCustomerAsync();

        (await _client.DeleteAsync($"/api/v1/customers/{customerId}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Invoice_list_finds_drafts_by_customer_name()
    {
        var name = "List test " + Guid.NewGuid().ToString("N")[..8];
        var customerId = await CreateCustomerAsync(name);
        var productId = await CreateProductAsync(50m);
        await CreateDraftAsync(customerId, productId);
        await CreateDraftAsync(customerId, productId);

        var page = await _client.GetFromJsonAsync<PageDto>($"/api/v1/invoices?search={Uri.EscapeDataString(name)}", Json);

        page!.TotalCount.Should().Be(2);
        page.Items.Should().OnlyContain(i => i.CustomerName == name && i.Total == 53.50m);
    }

    private async Task<Guid> CreateCustomerAsync(string name = "Invoice test customer")
    {
        var response = await _client.PostAsJsonAsync("/api/v1/customers", new { name, taxId = RandomTaxId() });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<IdDto>())!.Id;
    }

    private async Task<Guid> CreateProductAsync(decimal unitPrice)
    {
        var sku = "INV-" + Guid.NewGuid().ToString("N")[..10].ToUpperInvariant();
        var response = await _client.PostAsJsonAsync("/api/v1/products", new { sku, name = "Widget", unit = "ชิ้น", unitPrice });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<IdDto>())!.Id;
    }

    private async Task CreateDraftAsync(Guid customerId, Guid productId)
    {
        var response = await _client.PostAsJsonAsync("/api/v1/invoices", new
        {
            customerId,
            vatMode = "Exclusive",
            withholdingTaxRate = 0,
            lines = new object[] { new { productId, quantity = 1 } },
        });
        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    /// <summary>Random 12 digits plus the mod-11 check digit, so each test gets its own customer.</summary>
    private static string RandomTaxId()
    {
        var digits = Enumerable.Range(0, 12).Select(_ => Random.Shared.Next(10)).ToArray();
        var sum = digits.Select((d, i) => d * (13 - i)).Sum();
        return string.Concat(digits) + (11 - sum % 11) % 10;
    }

    private sealed record IdDto(Guid Id);

    private sealed record ActiveDto(Guid Id, bool IsActive);

    private sealed record LineDto(int LineNumber, Guid? ProductId, string Description, string Unit, decimal Quantity, decimal UnitPrice, decimal Discount, decimal Amount);

    private sealed record InvoiceDto(
        Guid Id,
        string Status,
        string? DocumentNumber,
        string VatMode,
        IReadOnlyList<LineDto> Lines,
        decimal Subtotal,
        decimal VatableAmount,
        decimal VatAmount,
        decimal Total,
        decimal WithholdingTaxAmount,
        decimal AmountDue);

    private sealed record SummaryDto(Guid Id, string CustomerName, decimal Total);

    private sealed record PageDto(IReadOnlyList<SummaryDto> Items, int TotalCount);
}
