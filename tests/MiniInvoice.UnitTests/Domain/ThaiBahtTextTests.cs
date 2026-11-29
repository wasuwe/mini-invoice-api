using FluentAssertions;
using MiniInvoice.Domain.Common;

namespace MiniInvoice.UnitTests.Domain;

public class ThaiBahtTextTests
{
    // Expected values follow Excel's BAHTTEXT, the de facto standard on Thai invoices.
    [Theory]
    [InlineData("0", "ศูนย์บาทถ้วน")]
    [InlineData("1", "หนึ่งบาทถ้วน")]
    [InlineData("10", "สิบบาทถ้วน")]
    [InlineData("11", "สิบเอ็ดบาทถ้วน")]
    [InlineData("20", "ยี่สิบบาทถ้วน")]
    [InlineData("21", "ยี่สิบเอ็ดบาทถ้วน")]
    [InlineData("101", "หนึ่งร้อยเอ็ดบาทถ้วน")]
    [InlineData("110", "หนึ่งร้อยสิบบาทถ้วน")]
    [InlineData("1001", "หนึ่งพันเอ็ดบาทถ้วน")]
    [InlineData("10400", "หนึ่งหมื่นสี่ร้อยบาทถ้วน")]
    [InlineData("107214", "หนึ่งแสนเจ็ดพันสองร้อยสิบสี่บาทถ้วน")]
    [InlineData("1000000", "หนึ่งล้านบาทถ้วน")]
    [InlineData("1000001", "หนึ่งล้านเอ็ดบาทถ้วน")]
    [InlineData("11000000", "สิบเอ็ดล้านบาทถ้วน")]
    [InlineData("21000021", "ยี่สิบเอ็ดล้านยี่สิบเอ็ดบาทถ้วน")]
    [InlineData("1000000000000", "หนึ่งล้านล้านบาทถ้วน")]
    public void Whole_baht(string amount, string expected)
    {
        ThaiBahtText.Convert(decimal.Parse(amount)).Should().Be(expected);
    }

    [Theory]
    [InlineData("0.01", "หนึ่งสตางค์")]
    [InlineData("0.50", "ห้าสิบสตางค์")]
    [InlineData("0.21", "ยี่สิบเอ็ดสตางค์")]
    [InlineData("1.01", "หนึ่งบาทหนึ่งสตางค์")]
    [InlineData("1250.50", "หนึ่งพันสองร้อยห้าสิบบาทห้าสิบสตางค์")]
    [InlineData("534.99", "ห้าร้อยสามสิบสี่บาทเก้าสิบเก้าสตางค์")]
    [InlineData("29158.88", "สองหมื่นเก้าพันหนึ่งร้อยห้าสิบแปดบาทแปดสิบแปดสตางค์")]
    public void Baht_and_satang(string amount, string expected)
    {
        ThaiBahtText.Convert(decimal.Parse(amount)).Should().Be(expected);
    }

    [Fact]
    public void Rounds_to_satang_half_away_from_zero_and_handles_negative()
    {
        ThaiBahtText.Convert(0.005m).Should().Be("หนึ่งสตางค์");
        ThaiBahtText.Convert(-100m).Should().Be("ลบหนึ่งร้อยบาทถ้วน");
    }
}
