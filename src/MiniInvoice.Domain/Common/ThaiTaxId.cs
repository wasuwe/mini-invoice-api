namespace MiniInvoice.Domain.Common;

/// <summary>
/// Thai 13-digit taxpayer identification number (also the national ID for individuals).
/// The last digit is a mod-11 check digit over the first twelve.
/// </summary>
public static class ThaiTaxId
{
    public const int Length = 13;

    public static bool IsValid(string? value)
    {
        if (value is null || value.Length != Length || !value.All(char.IsAsciiDigit))
        {
            return false;
        }

        var sum = 0;
        for (var i = 0; i < Length - 1; i++)
        {
            sum += (value[i] - '0') * (Length - i);
        }

        var checkDigit = (11 - sum % 11) % 10;
        return value[Length - 1] - '0' == checkDigit;
    }
}
