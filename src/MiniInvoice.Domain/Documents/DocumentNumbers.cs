using System.Globalization;

namespace MiniInvoice.Domain.Documents;

/// <summary>
/// Document number format: <c>{prefix}-{yyyyMM}-{running number}</c>, e.g. <c>INV-202611-0001</c>.
/// The month is the Gregorian month in Thai local time (UTC+7) when the document is issued;
/// the running number restarts at 1 every month for each document type.
/// </summary>
public static class DocumentNumbers
{
    /// <summary>Thailand is UTC+7 all year (no daylight saving).</summary>
    public static readonly TimeSpan ThaiOffset = TimeSpan.FromHours(7);

    public static DateTimeOffset ToThaiTime(DateTimeOffset instant) => instant.ToOffset(ThaiOffset);

    /// <summary>
    /// <c>yyyyMM</c> in the Gregorian calendar. Invariant culture is required: under th-TH,
    /// "yyyy" formats as the Buddhist year (2569 instead of 2026).
    /// </summary>
    public static string PeriodOf(DateTimeOffset instant) =>
        ToThaiTime(instant).ToString("yyyyMM", CultureInfo.InvariantCulture);

    public static string Prefix(DocumentType type) => type switch
    {
        DocumentType.Invoice => "INV",
        DocumentType.Receipt => "RC",
        DocumentType.CreditNote => "CN",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };

    public static string Format(DocumentType type, string period, int number)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        return string.Create(CultureInfo.InvariantCulture, $"{Prefix(type)}-{period}-{number:D4}");
    }
}
