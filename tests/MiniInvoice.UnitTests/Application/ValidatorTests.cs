using FluentAssertions;
using MiniInvoice.Application.Common;
using MiniInvoice.Application.Customers;
using MiniInvoice.Application.Products;

namespace MiniInvoice.UnitTests.Application;

public class ValidatorTests
{
    private static readonly CustomerRequest ValidCustomer =
        new("Acme Co., Ltd.", "0105536000313", null, "Bangkok", "billing@acme.example", "02-000-0000");

    private static readonly ProductRequest ValidProduct = new("AB-001", "Widget", "ชิ้น", 120.50m);

    [Fact]
    public void Valid_customer_passes()
    {
        new CustomerRequestValidator().Validate(ValidCustomer).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Customer_with_bad_tax_id_branch_and_email_reports_each_field()
    {
        var request = ValidCustomer with { TaxId = "0105536000314", BranchCode = "1", Email = "not-an-email" };

        var result = new CustomerRequestValidator().Validate(request);

        result.Errors.Select(e => e.PropertyName).Should()
            .BeEquivalentTo(nameof(CustomerRequest.TaxId), nameof(CustomerRequest.BranchCode), nameof(CustomerRequest.Email));
    }

    [Fact]
    public void Customer_name_is_required()
    {
        var result = new CustomerRequestValidator().Validate(ValidCustomer with { Name = " " });

        result.Errors.Should().ContainSingle(e => e.PropertyName == nameof(CustomerRequest.Name));
    }

    [Fact]
    public void Valid_product_passes()
    {
        new ProductRequestValidator().Validate(ValidProduct).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("", "Sku")]
    [InlineData("-AB", "Sku")]
    [InlineData("AB 001", "Sku")]
    public void Product_sku_format_is_enforced(string sku, string property)
    {
        var result = new ProductRequestValidator().Validate(ValidProduct with { Sku = sku });

        result.Errors.Should().Contain(e => e.PropertyName == property);
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("10.005")]
    public void Product_price_must_be_non_negative_with_two_decimals(string price)
    {
        var result = new ProductRequestValidator().Validate(ValidProduct with { UnitPrice = decimal.Parse(price) });

        result.Errors.Should().Contain(e => e.PropertyName == nameof(ProductRequest.UnitPrice));
    }

    [Theory]
    [InlineData(0, 20, false)]
    [InlineData(1, 0, false)]
    [InlineData(1, 101, false)]
    [InlineData(1, 100, true)]
    [InlineData(3, 1, true)]
    public void Page_query_limits(int page, int pageSize, bool expected)
    {
        var result = new PageQueryValidator().Validate(new PageQuery { Page = page, PageSize = pageSize });

        result.IsValid.Should().Be(expected);
    }

    [Theory]
    [InlineData(0, 20, 0)]
    [InlineData(20, 20, 1)]
    [InlineData(21, 20, 2)]
    public void Paged_result_total_pages(int total, int pageSize, int expectedPages)
    {
        new PagedResult<int>([], 1, pageSize, total).TotalPages.Should().Be(expectedPages);
    }
}
