namespace MiniInvoice.Domain.Documents;

/// <summary>Kinds of documents that receive their own running number.</summary>
public enum DocumentType
{
    Invoice = 1,
    Receipt = 2,
    CreditNote = 3,
}
