using Microsoft.Extensions.Options;
using MiniInvoice.Application.Invoices;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace MiniInvoice.Infrastructure.Documents;

internal sealed class QuestPdfInvoiceRenderer(IOptions<SellerOptions> seller) : IInvoiceDocumentRenderer
{
    private static readonly Lazy<bool> Initialized = new(Initialize);

    public byte[] RenderPdf(InvoiceResponse invoice)
    {
        _ = Initialized.Value;
        return new InvoicePdfDocument(invoice, seller.Value).GeneratePdf();
    }

    /// <summary>One-time QuestPDF setup: license and the embedded Thai font.</summary>
    internal static bool Initialize()
    {
        // QuestPDF Community license: free for individuals, open source and companies under
        // USD 1M annual revenue. See https://www.questpdf.com/license/ before commercial use.
        QuestPDF.Settings.License = LicenseType.Community;

        // Only the embedded fonts are used, so output does not depend on fonts installed on the host.
        QuestPDF.Settings.UseSystemFonts = false;

        var assembly = typeof(QuestPdfInvoiceRenderer).Assembly;
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)))
        {
            using var stream = assembly.GetManifestResourceStream(name)!;
            FontManager.RegisterFontFromStream(stream);
        }

        return true;
    }
}
