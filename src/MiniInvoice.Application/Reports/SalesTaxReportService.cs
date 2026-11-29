using System.Globalization;
using System.Text;
using FluentValidation;
using FluentValidation.Results;
using MiniInvoice.Application.CreditNotes;
using MiniInvoice.Application.Invoices;
using MiniInvoice.Domain.Invoices;

namespace MiniInvoice.Application.Reports;

public sealed record SalesTaxRow(
    DateOnly Date,
    string DocumentNumber,
    string DocumentType,
    string? Reference,
    string CustomerName,
    string CustomerTaxId,
    string CustomerBranchCode,
    decimal VatableAmount,
    decimal VatAmount,
    bool Void);

/// <summary>
/// Output-tax report for one month (รายงานภาษีขาย): every tax invoice issued in the month, void ones
/// included with zero amounts so the numbering has no gaps, and credit notes as negative rows.
/// </summary>
public sealed record SalesTaxReport(string Period, IReadOnlyList<SalesTaxRow> Rows, decimal TotalVatableAmount, decimal TotalVatAmount);

public sealed class SalesTaxReportService(IInvoiceRepository invoices, ICreditNoteRepository creditNotes)
{
    public const string InvoiceType = "Invoice";
    public const string CreditNoteType = "CreditNote";

    public async Task<SalesTaxReport> BuildAsync(string? period, CancellationToken ct = default)
    {
        var (from, to) = ParsePeriod(period);

        var rows = new List<SalesTaxRow>();
        foreach (var invoice in await invoices.ListIssuedBetweenAsync(from, to, ct))
        {
            var isVoid = invoice.Status == InvoiceStatus.Void;
            rows.Add(new SalesTaxRow(
                invoice.IssueDate!.Value, invoice.DocumentNumber!, InvoiceType, null,
                invoice.CustomerName, invoice.CustomerTaxId, invoice.CustomerBranchCode,
                isVoid ? 0m : invoice.VatableAmount,
                isVoid ? 0m : invoice.VatAmount,
                isVoid));
        }

        var notes = await creditNotes.ListIssuedBetweenAsync(from, to, ct);
        if (notes.Count > 0)
        {
            // The referenced invoice may be from an earlier month, so look it up directly.
            var referenced = (await invoices.FindManyAsync(notes.Select(n => n.InvoiceId).Distinct().ToList(), ct))
                .ToDictionary(i => i.Id);

            foreach (var note in notes)
            {
                var invoice = referenced[note.InvoiceId];
                rows.Add(new SalesTaxRow(
                    note.IssueDate, note.DocumentNumber, CreditNoteType, invoice.DocumentNumber,
                    invoice.CustomerName, invoice.CustomerTaxId, invoice.CustomerBranchCode,
                    -note.NetAmount, -note.VatAmount, Void: false));
            }
        }

        var ordered = rows.OrderBy(r => r.Date).ThenBy(r => r.DocumentNumber, StringComparer.Ordinal).ToList();
        return new SalesTaxReport(period!, ordered, ordered.Sum(r => r.VatableAmount), ordered.Sum(r => r.VatAmount));
    }

    /// <summary>
    /// CSV for spreadsheets: UTF-8 with BOM (so Excel shows Thai), Thai column headings,
    /// ISO dates and plain numbers, and a totals line.
    /// </summary>
    public static byte[] ToCsv(SalesTaxReport report)
    {
        var csv = new StringBuilder();
        csv.AppendLine("วันที่,เลขที่เอกสาร,ประเภท,อ้างอิงใบกำกับภาษี,ชื่อผู้ซื้อ,เลขประจำตัวผู้เสียภาษี,สาขา,มูลค่าสินค้าหรือบริการ,ภาษีมูลค่าเพิ่ม,หมายเหตุ");

        foreach (var r in report.Rows)
        {
            csv.AppendJoin(',',
                r.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                Field(r.DocumentNumber),
                r.DocumentType == CreditNoteType ? "ใบลดหนี้" : "ใบกำกับภาษี",
                Field(r.Reference),
                Field(r.CustomerName),
                Field(r.CustomerTaxId),
                Field(r.CustomerBranchCode),
                Number(r.VatableAmount),
                Number(r.VatAmount),
                r.Void ? "ยกเลิก" : "").AppendLine();
        }

        csv.AppendJoin(',', "", "", "", "", "รวม", "", "", Number(report.TotalVatableAmount), Number(report.TotalVatAmount), "").AppendLine();
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(csv.ToString())];
    }

    private static (DateOnly From, DateOnly To) ParsePeriod(string? period)
    {
        if (period is { Length: 6 }
            && period.All(char.IsAsciiDigit)
            && DateOnly.TryParseExact(period + "01", "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var first))
        {
            return (first, first.AddMonths(1).AddDays(-1));
        }

        throw new ValidationException([new ValidationFailure("Period", "'Period' must be a month in yyyyMM format, e.g. 202611.")]);
    }

    private static string Number(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>Quotes a field when needed and neutralizes spreadsheet formulas (=, +, -, @).</summary>
    private static string Field(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "";
        }

        if (value[0] is '=' or '+' or '-' or '@')
        {
            value = "'" + value;
        }

        return value.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? $"\"{value.Replace("\"", "\"\"")}\"" : value;
    }
}
