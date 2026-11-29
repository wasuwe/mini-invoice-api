using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MiniInvoice.Application.Auth;
using MiniInvoice.Domain.Users;

namespace MiniInvoice.Infrastructure.Persistence.Repositories;

internal sealed class UserRepository(AppDbContext db) : IUserRepository
{
    public Task<AppUser?> FindByEmailAsync(string email, CancellationToken cancellationToken = default) =>
        db.Users.FirstOrDefaultAsync(u => u.Email == email, cancellationToken);

    public Task<AppUser?> FirstActiveInRoleAsync(UserRole role, CancellationToken cancellationToken = default) =>
        db.Users.Where(u => u.Role == role && u.IsActive).OrderBy(u => u.CreatedAt).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<AppUser>> ListAsync(CancellationToken cancellationToken = default) =>
        await db.Users.AsNoTracking().OrderBy(u => u.Role).ThenBy(u => u.Email).ToListAsync(cancellationToken);

    public void Add(AppUser user) => db.Users.Add(user);
}

internal sealed class AppUserConfiguration : IEntityTypeConfiguration<AppUser>
{
    public void Configure(EntityTypeBuilder<AppUser> builder)
    {
        builder.ToTable("AppUser");
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id).ValueGeneratedNever();
        builder.Property(u => u.Email).HasMaxLength(AppUser.EmailMaxLength).IsUnicode(false).IsRequired();
        builder.Property(u => u.DisplayName).HasMaxLength(AppUser.DisplayNameMaxLength).IsRequired();
        builder.Property(u => u.Role).HasConversion<byte>();
        builder.Property(u => u.PasswordHash).HasMaxLength(200).IsUnicode(false).IsRequired();
        builder.HasIndex(u => u.Email).IsUnique();
    }
}
