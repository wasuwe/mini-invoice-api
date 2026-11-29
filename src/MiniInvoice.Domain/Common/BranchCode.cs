namespace MiniInvoice.Domain.Common;

/// <summary>
/// Revenue Department branch code printed on tax invoices: five digits, <c>00000</c> = head office.
/// </summary>
public static class BranchCode
{
    public const int Length = 5;
    public const string HeadOffice = "00000";

    public static bool IsValid(string? value) =>
        value is not null && value.Length == Length && value.All(char.IsAsciiDigit);
}
