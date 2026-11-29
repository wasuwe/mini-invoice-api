using System.Globalization;
using MiniInvoice.Application.Invoices;
using MiniInvoice.Domain.Common;
using MiniInvoice.Domain.Invoices;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace MiniInvoice.Infrastructure.Documents;

/// <summary>
/// A4 Thai invoice / tax invoice (ใบแจ้งหนี้ / ใบกำกับภาษี) with the fields the Revenue Department
/// expects: seller and buyer names, addresses, tax IDs and branches, document number and date,
/// line items, value before VAT, VAT, and the total in Thai words.
/// </summary>
public sealed class InvoicePdfDocument(InvoiceResponse invoice, SellerOptions seller) : IDocument
{
    public const string FontFamily = "Sarabun";

    // Thai documents print dates in the Buddhist Era (th-TH's default calendar): 29 พฤศจิกายน 2569.
    private static readonly CultureInfo Thai = CultureInfo.GetCultureInfo("th-TH");

    private static readonly string Border = Colors.Grey.Lighten1;
    private static readonly string Accent = Colors.Blue.Darken3;

    public void Compose(IDocumentContainer container)
    {
        container.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(1.4f, Unit.Centimetre);
            page.DefaultTextStyle(t => t.FontFamily(FontFamily).FontSize(10).LineHeight(1.25f));

            page.Header().Element(ComposeHeader);
            page.Content().PaddingVertical(10).Element(ComposeContent);
            page.Footer().Element(ComposeFooter);

            var stamp = invoice.Status switch
            {
                InvoiceStatus.Draft => "ฉบับร่าง",
                InvoiceStatus.Void => "ยกเลิก",
                _ => null,
            };

            if (stamp is not null)
            {
                // Behind the content and semi-transparent (#AARRGGBB), so it marks the page without hiding figures.
                page.Background().AlignCenter().AlignMiddle().Rotate(-30)
                    .Text(stamp).FontSize(110).Bold().FontColor("#33E53935");
            }
        });
    }

    private void ComposeHeader(IContainer container)
    {
        container.Row(row =>
        {
            row.RelativeItem(3).Column(col =>
            {
                col.Item().Text(seller.Name).FontSize(14).Bold().FontColor(Accent);
                col.Item().Text(seller.Address);
                col.Item().Text($"เลขประจำตัวผู้เสียภาษี {FormatTaxId(seller.TaxId)}  {BranchLabel(seller.BranchCode)}");
                if (!string.IsNullOrWhiteSpace(seller.Phone))
                {
                    col.Item().Text($"โทร {seller.Phone}");
                }
            });

            row.RelativeItem(2).AlignRight().Column(col =>
            {
                col.Item().AlignRight().Text("ใบแจ้งหนี้ / ใบกำกับภาษี").FontSize(16).Bold().FontColor(Accent);
                col.Item().AlignRight().Text("INVOICE / TAX INVOICE").FontSize(9).FontColor(Colors.Grey.Darken1);
                col.Item().AlignRight().Text(invoice.Status == InvoiceStatus.Draft
                    ? "ฉบับร่าง ยังไม่ใช่ใบกำกับภาษี"
                    : "ต้นฉบับ (Original)").FontSize(9);
            });
        });
    }

    private void ComposeContent(IContainer container)
    {
        container.Column(col =>
        {
            col.Spacing(10);
            col.Item().Element(ComposeParties);
            col.Item().Element(ComposeLines);
            col.Item().Element(ComposeTotals);

            if (invoice.Status == InvoiceStatus.Void && invoice.VoidReason is not null)
            {
                col.Item().Text($"ยกเลิกเมื่อ {FormatDate(invoice.VoidedAt)}  เหตุผล: {invoice.VoidReason}").FontColor(Colors.Red.Darken2);
            }

            if (invoice.AmountPaid > 0 || invoice.CreditedAmount > 0)
            {
                var credited = invoice.CreditedAmount > 0 ? $"  ลดหนี้แล้ว {Money(invoice.CreditedAmount)} บาท" : "";
                col.Item().Text($"รับชำระแล้ว {Money(invoice.AmountPaid)} บาท{credited}  คงค้าง {Money(invoice.Balance)} บาท").Bold();
            }

            if (!string.IsNullOrWhiteSpace(invoice.Notes))
            {
                col.Item().Text($"หมายเหตุ: {invoice.Notes}");
            }

            col.Item().PaddingTop(25).Element(ComposeSignatures);
        });
    }

    private void ComposeParties(IContainer container)
    {
        var customer = invoice.Customer;

        container.Row(row =>
        {
            row.Spacing(10);

            row.RelativeItem(3).Border(0.75f).BorderColor(Border).Padding(8).Column(col =>
            {
                col.Item().Text("ลูกค้า / Customer").FontSize(9).FontColor(Colors.Grey.Darken1);
                col.Item().Text(customer.Name).Bold();
                if (!string.IsNullOrWhiteSpace(customer.Address))
                {
                    col.Item().Text(customer.Address);
                }

                col.Item().Text($"เลขประจำตัวผู้เสียภาษี {FormatTaxId(customer.TaxId)}  {BranchLabel(customer.BranchCode)}");
            });

            row.RelativeItem(2).Border(0.75f).BorderColor(Border).Padding(8).Column(col =>
            {
                InfoLine(col, "เลขที่ / No.", invoice.DocumentNumber ?? "(ยังไม่ออกเลข)");
                InfoLine(col, "วันที่ / Date", FormatDate(invoice.IssueDate) ?? "-");
                InfoLine(col, "ครบกำหนด / Due", FormatDate(invoice.DueDate) ?? "-");
                InfoLine(col, "ราคา", invoice.VatMode == VatMode.Inclusive ? "รวมภาษีมูลค่าเพิ่มแล้ว" : "ยังไม่รวมภาษีมูลค่าเพิ่ม");
            });
        });
    }

    private static void InfoLine(ColumnDescriptor col, string label, string value) =>
        col.Item().Row(r =>
        {
            r.ConstantItem(80).Text(label).FontColor(Colors.Grey.Darken1);
            r.RelativeItem().Text(value).Bold();
        });

    private void ComposeLines(IContainer container)
    {
        container.Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.ConstantColumn(30);
                c.RelativeColumn(5);
                c.RelativeColumn(1.3f);
                c.RelativeColumn(1.2f);
                c.RelativeColumn(1.8f);
                c.RelativeColumn(1.5f);
                c.RelativeColumn(2);
            });

            table.Header(h =>
            {
                foreach (var (text, right) in new[]
                {
                    ("ที่", false), ("รายการ", false), ("จำนวน", true), ("หน่วย", false),
                    ("ราคาต่อหน่วย", true), ("ส่วนลด", true), ("จำนวนเงิน", true),
                })
                {
                    var cell = h.Cell().Background(Accent).PaddingVertical(4).PaddingHorizontal(5);
                    (right ? cell.AlignRight() : cell).Text(text).FontColor(Colors.White).Bold();
                }
            });

            foreach (var line in invoice.Lines)
            {
                var shade = line.LineNumber % 2 == 0 ? Colors.Grey.Lighten4 : Colors.White;
                IContainer Cell(bool right = false)
                {
                    var c = table.Cell().Background(shade).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2)
                        .PaddingVertical(4).PaddingHorizontal(5);
                    return right ? c.AlignRight() : c;
                }

                Cell().Text(line.LineNumber.ToString(CultureInfo.InvariantCulture));
                Cell().Text(line.Description);
                Cell(right: true).Text(Quantity(line.Quantity));
                Cell().Text(line.Unit);
                Cell(right: true).Text(Money(line.UnitPrice));
                Cell(right: true).Text(line.Discount == 0 ? "-" : Money(line.Discount));
                Cell(right: true).Text(Money(line.Amount));
            }
        });
    }

    private void ComposeTotals(IContainer container)
    {
        container.Row(row =>
        {
            row.Spacing(10);

            row.RelativeItem(3).AlignBottom().Background(Colors.Grey.Lighten4).Padding(8).Column(col =>
            {
                col.Item().Text("จำนวนเงินรวมทั้งสิ้น (ตัวอักษร)").FontSize(9).FontColor(Colors.Grey.Darken1);
                col.Item().Text($"({ThaiBahtText.Convert(invoice.Total)})").Bold();
            });

            row.RelativeItem(2).Column(col =>
            {
                TotalLine(col, "รวมเป็นเงิน", invoice.Subtotal);
                if (invoice.VatMode == VatMode.Inclusive)
                {
                    TotalLine(col, "มูลค่าก่อนภาษีมูลค่าเพิ่ม", invoice.VatableAmount);
                }

                TotalLine(col, $"ภาษีมูลค่าเพิ่ม {Rate(invoice.VatRate)}%", invoice.VatAmount);
                TotalLine(col, "จำนวนเงินรวมทั้งสิ้น", invoice.Total, emphasize: true);

                if (invoice.WithholdingTaxAmount > 0)
                {
                    TotalLine(col, $"หักภาษี ณ ที่จ่าย {Rate(invoice.WithholdingTaxRate)}%", -invoice.WithholdingTaxAmount);
                    TotalLine(col, "ยอดชำระสุทธิ", invoice.AmountDue, emphasize: true);
                }
            });
        });
    }

    private static void TotalLine(ColumnDescriptor col, string label, decimal amount, bool emphasize = false) =>
        col.Item().BorderBottom(emphasize ? 1.5f : 0.5f).BorderColor(emphasize ? Accent : Colors.Grey.Lighten2)
            .PaddingVertical(3).Row(r =>
            {
                var text = r.RelativeItem().Text(label);
                var value = r.ConstantItem(95).AlignRight().Text(Money(amount));
                if (emphasize)
                {
                    text.Bold();
                    value.Bold();
                }
            });

    private static void ComposeSignatures(IContainer container)
    {
        container.Row(row =>
        {
            row.Spacing(40);
            foreach (var label in new[] { "ผู้รับวางบิล / Received by", "ผู้มีอำนาจลงนาม / Authorized signature" })
            {
                row.RelativeItem().Column(col =>
                {
                    col.Item().PaddingTop(30).LineHorizontal(0.75f).LineColor(Colors.Grey.Darken1);
                    col.Item().AlignCenter().Text(label).FontSize(9);
                    col.Item().AlignCenter().Text("วันที่ ........./........./.........").FontSize(9).FontColor(Colors.Grey.Darken1);
                });
            }
        });
    }

    private void ComposeFooter(IContainer container)
    {
        container.Column(col =>
        {
            if (!string.IsNullOrWhiteSpace(seller.FooterNote))
            {
                col.Item().AlignCenter().Text(seller.FooterNote).FontSize(8).FontColor(Colors.Grey.Darken1);
            }

            col.Item().AlignRight().Text(t =>
            {
                t.DefaultTextStyle(s => s.FontSize(8).FontColor(Colors.Grey.Darken1));
                t.Span("หน้า ");
                t.CurrentPageNumber();
                t.Span(" / ");
                t.TotalPages();
            });
        });
    }

    private static string Money(decimal value) => value.ToString("#,##0.00", CultureInfo.InvariantCulture);

    private static string Quantity(decimal value) => value.ToString("#,##0.####", CultureInfo.InvariantCulture);

    private static string Rate(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string? FormatDate(DateOnly? date) => date?.ToString("d MMMM yyyy", Thai);

    private static string? FormatDate(DateTimeOffset? at) =>
        at is null ? null : FormatDate(DateOnly.FromDateTime(Domain.Documents.DocumentNumbers.ToThaiTime(at.Value).DateTime));

    private static string BranchLabel(string branchCode) =>
        branchCode == BranchCode.HeadOffice ? "สำนักงานใหญ่" : $"สาขาที่ {branchCode}";

    /// <summary>0105536000313 → 0-1055-36000-31-3, the grouping printed on Thai documents.</summary>
    private static string FormatTaxId(string taxId) =>
        taxId.Length == ThaiTaxId.Length
            ? $"{taxId[0]}-{taxId[1..5]}-{taxId[5..10]}-{taxId[10..12]}-{taxId[12]}"
            : taxId;
}
