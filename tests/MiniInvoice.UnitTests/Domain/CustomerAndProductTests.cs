using FluentAssertions;
using MiniInvoice.Domain.Customers;
using MiniInvoice.Domain.Products;

namespace MiniInvoice.UnitTests.Domain;

public class CustomerAndProductTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 3, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Customer_trims_text_and_turns_blank_optionals_into_null()
    {
        var customer = new Customer("  Acme Co., Ltd.  ", "0105536000313", "00000", "   ", " a@b.co ", "", Now);

        customer.Name.Should().Be("Acme Co., Ltd.");
        customer.Address.Should().BeNull();
        customer.Email.Should().Be("a@b.co");
        customer.Phone.Should().BeNull();
        customer.CreatedAt.Should().Be(Now);
        customer.UpdatedAt.Should().Be(Now);
        customer.Id.Should().NotBeEmpty();
    }

    [Fact]
    public void Customer_update_keeps_created_at_and_moves_updated_at()
    {
        var customer = new Customer("Acme", "0105536000313", "00000", null, null, null, Now);
        var later = Now.AddHours(1);

        customer.Update("Acme 2", "0105536000313", "00001", null, null, null, later);

        customer.CreatedAt.Should().Be(Now);
        customer.UpdatedAt.Should().Be(later);
        customer.BranchCode.Should().Be("00001");
    }

    [Fact]
    public void Customer_rejects_invalid_tax_id()
    {
        var act = () => new Customer("Acme", "0105536000314", "00000", null, null, null, Now);

        act.Should().Throw<ArgumentException>().WithParameterName("taxId");
    }

    [Fact]
    public void Product_normalizes_sku_to_upper_case()
    {
        var product = new Product(" ab-001 ", "Widget", "ชิ้น", 120.50m, Now);

        product.Sku.Should().Be("AB-001");
        product.UnitPrice.Should().Be(120.50m);
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(1.005)]
    public void Product_rejects_negative_or_sub_satang_price(double price)
    {
        var act = () => new Product("AB-001", "Widget", "ชิ้น", (decimal)price, Now);

        act.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("unitPrice");
    }
}
