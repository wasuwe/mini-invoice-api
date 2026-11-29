namespace MiniInvoice.Infrastructure.Documents;

/// <summary>
/// The issuing company printed at the top of every document (section <c>Seller</c>).
/// The defaults describe a fictional demo company; set real values per deployment.
/// </summary>
public sealed class SellerOptions
{
    public const string SectionName = "Seller";

    public string Name { get; set; } = "บริษัท มินิ อินวอยซ์ เดโม จำกัด (ตัวอย่าง)";

    public string TaxId { get; set; } = "0000000000001";

    public string BranchCode { get; set; } = "00000";

    public string Address { get; set; } = "เลขที่ 1 อาคารตัวอย่าง ถนนสมมติ แขวงทดลอง เขตเดโม กรุงเทพมหานคร 10000";

    public string? Phone { get; set; } = "02-000-0000";

    /// <summary>Printed in the footer, e.g. to say the document is a sample.</summary>
    public string? FooterNote { get; set; } = "เอกสารตัวอย่างจากระบบสาธิต Mini Invoice API ไม่สามารถใช้อ้างอิงทางภาษีได้";
}
