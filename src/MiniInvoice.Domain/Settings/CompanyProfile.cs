using MiniInvoice.Domain.Common;

namespace MiniInvoice.Domain.Settings;

/// <summary>
/// The issuing company printed on every document (ผู้ขาย / ผู้ออกใบกำกับภาษี). A single row.
/// </summary>
public class CompanyProfile
{
    public const int SingletonId = 1;
    public const int NameMaxLength = 200;
    public const int AddressMaxLength = 500;
    public const int PhoneMaxLength = 30;
    public const int FooterNoteMaxLength = 300;

    private CompanyProfile() { } // EF Core

    public CompanyProfile(string name, string taxId, string branchCode, string address, string? phone, string? footerNote, DateTimeOffset now)
    {
        Id = SingletonId;
        Update(name, taxId, branchCode, address, phone, footerNote, now);
    }

    public int Id { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string TaxId { get; private set; } = string.Empty;

    public string BranchCode { get; private set; } = Common.BranchCode.HeadOffice;

    public string Address { get; private set; } = string.Empty;

    public string? Phone { get; private set; }

    /// <summary>Small print at the bottom of each document.</summary>
    public string? FooterNote { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public void Update(string name, string taxId, string branchCode, string address, string? phone, string? footerNote, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(address);
        if (!ThaiTaxId.IsValid(taxId))
        {
            throw new ArgumentException("Tax ID must be a valid 13-digit Thai tax ID.", nameof(taxId));
        }

        if (!Common.BranchCode.IsValid(branchCode))
        {
            throw new ArgumentException("Branch code must be 5 digits.", nameof(branchCode));
        }

        Name = name.Trim();
        TaxId = taxId;
        BranchCode = branchCode;
        Address = address.Trim();
        Phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
        FooterNote = string.IsNullOrWhiteSpace(footerNote) ? null : footerNote.Trim();
        UpdatedAt = now;
    }
}
