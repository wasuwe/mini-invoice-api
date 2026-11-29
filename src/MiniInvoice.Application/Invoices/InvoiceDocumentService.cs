using MiniInvoice.Application.Common;
using MiniInvoice.Domain.Invoices;

namespace MiniInvoice.Application.Invoices;

/// <summary>Printable documents for invoices.</summary>
public sealed class InvoiceDocumentService(IInvoiceRepository invoices, IInvoiceDocumentRenderer renderer, Settings.SettingsService settings)
{
    /// <summary>
    /// Tax invoice PDF. Drafts render with a "ฉบับร่าง" watermark and void invoices with "ยกเลิก",
    /// so a printed copy can never be mistaken for a valid tax invoice.
    /// </summary>
    public async Task<InvoiceDocument> RenderPdfAsync(Guid id, CancellationToken ct = default)
    {
        var invoice = await invoices.FindAsync(id, ct) ?? throw new NotFoundException("Invoice", id);
        var fileName = invoice.Status == InvoiceStatus.Draft || invoice.DocumentNumber is null
            ? $"draft-{invoice.Id.ToString()[..8]}.pdf"
            : $"{invoice.DocumentNumber}.pdf";

        var seller = await settings.GetCompanyAsync(ct);
        return new InvoiceDocument(renderer.RenderPdf(InvoiceResponse.From(invoice), seller), fileName, "application/pdf");
    }
}
