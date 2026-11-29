using System.Text;

namespace MiniInvoice.Domain.Common;

/// <summary>
/// Writes a baht amount in Thai words, as printed on tax invoices and receipts
/// (e.g. 1,250.50 → "หนึ่งพันสองร้อยห้าสิบบาทห้าสิบสตางค์"). Follows the same rules as
/// Excel's BAHTTEXT, which Thai accounting documents commonly use:
/// "เอ็ด" for a final 1 after higher digits (101 → หนึ่งร้อยเอ็ด, 1,000,001 → หนึ่งล้านเอ็ด),
/// "ยี่สิบ" for 20, "สิบ" (not "หนึ่งสิบ") for 10, and "ถ้วน" when there are no satang.
/// </summary>
public static class ThaiBahtText
{
    private static readonly string[] Digits = ["ศูนย์", "หนึ่ง", "สอง", "สาม", "สี่", "ห้า", "หก", "เจ็ด", "แปด", "เก้า"];
    private static readonly string[] Places = ["", "สิบ", "ร้อย", "พัน", "หมื่น", "แสน"];

    public static string Convert(decimal amount)
    {
        amount = Math.Round(amount, 2, MidpointRounding.AwayFromZero);
        if (amount == 0)
        {
            return "ศูนย์บาทถ้วน";
        }

        var text = new StringBuilder();
        if (amount < 0)
        {
            text.Append("ลบ");
            amount = -amount;
        }

        var baht = decimal.Truncate(amount);
        var satang = (int)((amount - baht) * 100);

        if (baht > 0)
        {
            text.Append(Number(baht)).Append("บาท");
        }

        text.Append(satang == 0 ? "ถ้วน" : Number(satang) + "สตางค์");
        return text.ToString();
    }

    /// <summary>Whole number in words, grouped by ล้าน (10^6).</summary>
    private static string Number(decimal value)
    {
        var groups = new List<int>();
        while (value > 0)
        {
            groups.Add((int)(value % 1_000_000));
            value = decimal.Truncate(value / 1_000_000);
        }

        var text = new StringBuilder();
        for (var g = groups.Count - 1; g >= 0; g--)
        {
            var hasHigher = g < groups.Count - 1;
            if (groups[g] > 0)
            {
                text.Append(Group(groups[g], hasHigher));
            }

            if (g > 0)
            {
                text.Append("ล้าน");
            }
        }

        return text.ToString();
    }

    /// <summary>0 &lt; <paramref name="n"/> &lt; 1,000,000.</summary>
    /// <param name="hasHigher">True when a higher ล้าน group precedes this one (affects "เอ็ด").</param>
    private static string Group(int n, bool hasHigher)
    {
        var text = new StringBuilder();
        var digits = n.ToString(System.Globalization.CultureInfo.InvariantCulture);

        for (var i = 0; i < digits.Length; i++)
        {
            var d = digits[i] - '0';
            var place = digits.Length - 1 - i;
            if (d == 0)
            {
                continue;
            }

            text.Append(place switch
            {
                0 when d == 1 && (n > 1 || hasHigher) => "เอ็ด",
                1 when d == 1 => "",
                1 when d == 2 => "ยี่",
                _ => Digits[d],
            });
            text.Append(Places[place]);
        }

        return text.ToString();
    }
}
