using MiniInvoice.Domain.Common;

namespace MiniInvoice.Domain.Customers;

/// <summary>A buyer that invoices are issued to. Tax ID + branch identify the legal entity.</summary>
public class Customer
{
    public const int NameMaxLength = 200;
    public const int AddressMaxLength = 500;
    public const int EmailMaxLength = 254;
    public const int PhoneMaxLength = 30;

    private Customer() { } // EF Core

    public Customer(
        string name,
        string taxId,
        string branchCode,
        string? address,
        string? email,
        string? phone,
        DateTimeOffset now)
    {
        Id = Guid.CreateVersion7(now);
        CreatedAt = now;
        Update(name, taxId, branchCode, address, email, phone, now);
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string TaxId { get; private set; } = string.Empty;

    public string BranchCode { get; private set; } = Common.BranchCode.HeadOffice;

    public string? Address { get; private set; }

    public string? Email { get; private set; }

    public string? Phone { get; private set; }

    /// <summary>Inactive customers stay on past invoices but cannot be put on new ones.</summary>
    public bool IsActive { get; private set; } = true;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public void SetActive(bool isActive, DateTimeOffset now)
    {
        IsActive = isActive;
        UpdatedAt = now;
    }

    public void Update(
        string name,
        string taxId,
        string branchCode,
        string? address,
        string? email,
        string? phone,
        DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Name is required.", nameof(name));
        }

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
        Address = NullIfBlank(address);
        Email = NullIfBlank(email);
        Phone = NullIfBlank(phone);
        UpdatedAt = now;
    }

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
