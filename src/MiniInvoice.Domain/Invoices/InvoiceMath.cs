namespace MiniInvoice.Domain.Invoices;

public sealed record InvoiceTotals(
    decimal Subtotal,
    decimal VatableAmount,
    decimal VatAmount,
    decimal Total,
    decimal WithholdingTaxAmount,
    decimal AmountDue);

/// <summary>
/// Money rules for invoices. Every amount is rounded to satang with
/// <see cref="MidpointRounding.AwayFromZero"/>; lines are rounded first, then summed.
/// </summary>
public static class InvoiceMath
{
    /// <summary>Standard Thai VAT rate, in percent.</summary>
    public const decimal StandardVatRate = 7m;

    /// <summary>Withholding tax rates (percent) accepted on an invoice; 0 = none.</summary>
    public static readonly IReadOnlySet<decimal> WithholdingTaxRates =
        new HashSet<decimal> { 0m, 1m, 1.5m, 2m, 3m, 5m, 10m, 15m };

    public static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    /// <summary>Gross line value before discount: quantity × unit price, rounded.</summary>
    public static decimal LineGross(decimal quantity, decimal unitPrice) => Round(quantity * unitPrice);

    /// <param name="lineAmounts">Line amounts after discount, already rounded.</param>
    /// <param name="vatRate">VAT rate in percent, e.g. 7.</param>
    /// <param name="withholdingTaxRate">Withholding tax rate in percent, applied to the pre-VAT amount.</param>
    public static InvoiceTotals Totals(
        IEnumerable<decimal> lineAmounts, VatMode vatMode, decimal vatRate, decimal withholdingTaxRate)
    {
        var subtotal = lineAmounts.Sum();

        decimal vatable, vat, total;
        if (vatMode == VatMode.Exclusive)
        {
            vatable = subtotal;
            vat = Round(subtotal * vatRate / 100m);
            total = subtotal + vat;
        }
        else
        {
            total = subtotal;
            vat = Round(subtotal * vatRate / (100m + vatRate));
            vatable = subtotal - vat;
        }

        var withholding = Round(vatable * withholdingTaxRate / 100m);
        return new InvoiceTotals(subtotal, vatable, vat, total, withholding, total - withholding);
    }
}
