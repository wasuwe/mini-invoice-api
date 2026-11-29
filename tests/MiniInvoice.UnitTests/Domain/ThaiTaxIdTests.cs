using FluentAssertions;
using MiniInvoice.Domain.Common;

namespace MiniInvoice.UnitTests.Domain;

public class ThaiTaxIdTests
{
    [Theory]
    [InlineData("0105536000313")]
    [InlineData("1234567890121")]
    [InlineData("0105555123450")]
    [InlineData("3100100012349")]
    public void Accepts_ids_with_correct_check_digit(string taxId)
    {
        ThaiTaxId.IsValid(taxId).Should().BeTrue();
    }

    [Theory]
    [InlineData("0105536000314")] // wrong check digit
    [InlineData("1234567890122")] // wrong check digit
    [InlineData("010553600031")]  // 12 digits
    [InlineData("01055360003130")] // 14 digits
    [InlineData("010553600031A")]
    [InlineData("0-1055-36000-31-3")]
    [InlineData("")]
    [InlineData(null)]
    public void Rejects_malformed_or_wrong_check_digit(string? taxId)
    {
        ThaiTaxId.IsValid(taxId).Should().BeFalse();
    }

    [Theory]
    [InlineData("00000", true)]
    [InlineData("00012", true)]
    [InlineData("0001", false)]
    [InlineData("000001", false)]
    [InlineData("0000A", false)]
    [InlineData(null, false)]
    public void Branch_code_must_be_five_digits(string? code, bool expected)
    {
        BranchCode.IsValid(code).Should().Be(expected);
    }
}
