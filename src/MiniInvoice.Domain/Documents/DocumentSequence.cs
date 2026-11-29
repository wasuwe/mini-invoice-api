namespace MiniInvoice.Domain.Documents;

/// <summary>
/// Running-number counter for one document type in one month (Thai local time).
/// The counter is advanced atomically in SQL (<c>UPDATE ... OUTPUT</c>) inside the
/// same transaction that issues the document, so numbers never repeat or skip.
/// </summary>
public class DocumentSequence
{
    private DocumentSequence() { } // EF Core

    public DocumentSequence(DocumentType documentType, string period)
    {
        if (period.Length != 6 || !period.All(char.IsAsciiDigit))
        {
            throw new ArgumentException("Period must be in yyyyMM format.", nameof(period));
        }

        DocumentType = documentType;
        Period = period;
    }

    public DocumentType DocumentType { get; private set; }

    /// <summary>Year and month in <c>yyyyMM</c> format, e.g. <c>202611</c>.</summary>
    public string Period { get; private set; } = string.Empty;

    public int LastNumber { get; private set; }
}
