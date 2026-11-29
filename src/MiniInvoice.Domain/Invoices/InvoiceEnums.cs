namespace MiniInvoice.Domain.Invoices;

public enum InvoiceStatus
{
    /// <summary>Editable; has no document number yet.</summary>
    Draft = 1,

    /// <summary>Numbered and frozen.</summary>
    Issued = 2,

    /// <summary>Cancelled after issuing. Keeps its document number; never reused.</summary>
    Void = 3,

    /// <summary>Issued and fully paid.</summary>
    Paid = 4,
}

/// <summary>How the line prices relate to VAT.</summary>
public enum VatMode
{
    /// <summary>Prices exclude VAT; VAT is added on top of the subtotal.</summary>
    Exclusive = 1,

    /// <summary>Prices already include VAT; VAT is extracted from the subtotal.</summary>
    Inclusive = 2,
}
