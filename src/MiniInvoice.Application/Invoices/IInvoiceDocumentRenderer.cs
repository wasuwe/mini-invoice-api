namespace MiniInvoice.Application.Invoices;

/// <summary>Turns an invoice into a printable document (a Thai tax invoice PDF).</summary>
public interface IInvoiceDocumentRenderer
{
    byte[] RenderPdf(InvoiceResponse invoice, Settings.CompanyProfileData seller);
}

public sealed record InvoiceDocument(byte[] Content, string FileName, string ContentType);
