using FluentValidation;
using MiniInvoice.Application.Common;
using MiniInvoice.Domain.Common;
using MiniInvoice.Domain.Settings;

namespace MiniInvoice.Application.Settings;

public sealed record CompanyProfileData(string Name, string TaxId, string BranchCode, string Address, string? Phone, string? FooterNote)
{
    public static CompanyProfileData From(CompanyProfile p) => new(p.Name, p.TaxId, p.BranchCode, p.Address, p.Phone, p.FooterNote);
}

/// <summary>
/// Segregation of duties (maker-checker). When enabled, voiding always needs a second person's
/// approval, and so does a credit note above <see cref="CreditNoteLimit"/> (baht, VAT included).
/// </summary>
public sealed record ApprovalPolicy(bool Enabled, decimal CreditNoteLimit)
{
    public bool VoidNeedsApproval => Enabled;

    public bool CreditNoteNeedsApproval(decimal amount) => Enabled && amount > CreditNoteLimit;
}

public sealed record SettingsResponse(CompanyProfileData Company, ApprovalPolicy Approvals);

public interface ICompanyProfileRepository
{
    Task<CompanyProfile?> FindAsync(CancellationToken cancellationToken = default);

    void Add(CompanyProfile profile);

    /// <summary>Used until an Admin saves a profile (from configuration).</summary>
    CompanyProfileData Defaults { get; }
}

public sealed class CompanyProfileValidator : AbstractValidator<CompanyProfileData>
{
    public CompanyProfileValidator()
    {
        RuleFor(c => c.Name).NotEmpty().MaximumLength(CompanyProfile.NameMaxLength);
        RuleFor(c => c.TaxId).Must(ThaiTaxId.IsValid).WithMessage("'Tax Id' must be a valid 13-digit Thai tax ID.");
        RuleFor(c => c.BranchCode).Must(BranchCode.IsValid).WithMessage("'Branch Code' must be 5 digits (00000 = head office).");
        RuleFor(c => c.Address).NotEmpty().MaximumLength(CompanyProfile.AddressMaxLength);
        RuleFor(c => c.Phone).MaximumLength(CompanyProfile.PhoneMaxLength);
        RuleFor(c => c.FooterNote).MaximumLength(CompanyProfile.FooterNoteMaxLength);
    }
}

public sealed class SettingsService(
    ICompanyProfileRepository companies,
    IUnitOfWork unitOfWork,
    IAuditLog audit,
    IValidator<CompanyProfileData> validator,
    ApprovalPolicy approvals,
    TimeProvider clock)
{
    public async Task<CompanyProfileData> GetCompanyAsync(CancellationToken ct = default) =>
        await companies.FindAsync(ct) is { } saved ? CompanyProfileData.From(saved) : companies.Defaults;

    public async Task<SettingsResponse> GetAsync(CancellationToken ct = default) =>
        new(await GetCompanyAsync(ct), approvals);

    public async Task<CompanyProfileData> UpdateCompanyAsync(CompanyProfileData request, CancellationToken ct = default)
    {
        await validator.EnsureValidAsync(request, ct);
        var now = clock.GetUtcNow();
        var profile = await companies.FindAsync(ct);
        if (profile is null)
        {
            profile = new CompanyProfile(request.Name, request.TaxId, request.BranchCode, request.Address, request.Phone, request.FooterNote, now);
            companies.Add(profile);
        }
        else
        {
            profile.Update(request.Name, request.TaxId, request.BranchCode, request.Address, request.Phone, request.FooterNote, now);
        }

        audit.Record(new AuditEntry("Company", CompanyProfile.SingletonId.ToString(), "CompanyUpdated", now,
            new Dictionary<string, string> { ["name"] = profile.Name, ["taxId"] = profile.TaxId, ["branchCode"] = profile.BranchCode }));
        await unitOfWork.SaveChangesAsync(ct);
        return CompanyProfileData.From(profile);
    }
}
