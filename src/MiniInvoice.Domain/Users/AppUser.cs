namespace MiniInvoice.Domain.Users;

/// <summary>What a user may do. Each role is a job function, not a permission list.</summary>
public enum UserRole
{
    /// <summary>Everything, including products and users.</summary>
    Admin = 1,

    /// <summary>Accounting: issue, record payments, void, credit notes, reports; also drafts.</summary>
    Accountant = 2,

    /// <summary>Sales: customers and drafts. Cannot issue invoices or touch money.</summary>
    Sales = 3,

    /// <summary>Internal audit: read-only access to everything, including reports and the audit trail.</summary>
    Auditor = 4,
}

/// <summary>A person who signs in. Passwords are stored only as a salted hash.</summary>
public class AppUser
{
    public const int EmailMaxLength = 254;
    public const int DisplayNameMaxLength = 100;

    private AppUser() { } // EF Core

    public AppUser(string email, string displayName, UserRole role, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        if (!Enum.IsDefined(role))
        {
            throw new ArgumentOutOfRangeException(nameof(role));
        }

        Id = Guid.CreateVersion7(now);
        Email = NormalizeEmail(email);
        DisplayName = displayName.Trim();
        Role = role;
        CreatedAt = now;
    }

    public Guid Id { get; private set; }

    /// <summary>Sign-in name; stored trimmed and lower-case, unique.</summary>
    public string Email { get; private set; } = string.Empty;

    public string DisplayName { get; private set; } = string.Empty;

    public UserRole Role { get; private set; }

    public string PasswordHash { get; private set; } = string.Empty;

    public bool IsActive { get; private set; } = true;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? LastSignInAt { get; private set; }

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    public void SetPasswordHash(string hash)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hash);
        PasswordHash = hash;
    }

    public void RecordSignIn(DateTimeOffset now) => LastSignInAt = now;
}
