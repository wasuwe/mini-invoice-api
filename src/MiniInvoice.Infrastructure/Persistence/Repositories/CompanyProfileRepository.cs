using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Options;
using MiniInvoice.Application.Settings;
using MiniInvoice.Domain.Settings;
using MiniInvoice.Infrastructure.Documents;

namespace MiniInvoice.Infrastructure.Persistence.Repositories;

internal sealed class CompanyProfileRepository(AppDbContext db, IOptions<SellerOptions> seller) : ICompanyProfileRepository
{
    public Task<CompanyProfile?> FindAsync(CancellationToken cancellationToken = default) =>
        db.CompanyProfiles.FirstOrDefaultAsync(p => p.Id == CompanyProfile.SingletonId, cancellationToken);

    public void Add(CompanyProfile profile) => db.CompanyProfiles.Add(profile);

    public CompanyProfileData Defaults => new(
        seller.Value.Name, seller.Value.TaxId, seller.Value.BranchCode, seller.Value.Address, seller.Value.Phone, seller.Value.FooterNote);
}

internal sealed class CompanyProfileConfiguration : IEntityTypeConfiguration<CompanyProfile>
{
    public void Configure(EntityTypeBuilder<CompanyProfile> builder)
    {
        builder.ToTable("CompanyProfile");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.Name).HasMaxLength(CompanyProfile.NameMaxLength).IsRequired();
        builder.Property(p => p.TaxId).HasMaxLength(13).IsFixedLength().IsUnicode(false).IsRequired();
        builder.Property(p => p.BranchCode).HasMaxLength(5).IsFixedLength().IsUnicode(false).IsRequired();
        builder.Property(p => p.Address).HasMaxLength(CompanyProfile.AddressMaxLength).IsRequired();
        builder.Property(p => p.Phone).HasMaxLength(CompanyProfile.PhoneMaxLength);
        builder.Property(p => p.FooterNote).HasMaxLength(CompanyProfile.FooterNoteMaxLength);
    }
}
