using FluentValidation;
using FluentValidation.Results;
using MiniInvoice.Application.Common;
using MiniInvoice.Domain.Users;

namespace MiniInvoice.Application.Auth;

public sealed record LoginRequest(string Email, string Password);

public sealed record DemoLoginRequest(UserRole Role);

public sealed record UserResponse(Guid Id, string Email, string DisplayName, UserRole Role, DateTimeOffset? LastSignInAt)
{
    public static UserResponse From(AppUser u) => new(u.Id, u.Email, u.DisplayName, u.Role, u.LastSignInAt);
}

public sealed record LoginResponse(string AccessToken, DateTimeOffset ExpiresAt, UserResponse User);

public sealed record IssuedToken(string AccessToken, DateTimeOffset ExpiresAt);

/// <summary>Creates signed access tokens (implemented in the API host).</summary>
public interface ITokenIssuer
{
    IssuedToken Issue(AppUser user);
}

/// <summary>Salted password hashing (implemented with ASP.NET Core Identity's hasher).</summary>
public interface IPasswordHasher
{
    string Hash(AppUser user, string password);

    bool Verify(AppUser user, string password);
}

public interface IUserRepository
{
    Task<AppUser?> FindByEmailAsync(string email, CancellationToken cancellationToken = default);

    Task<AppUser?> FirstActiveInRoleAsync(UserRole role, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AppUser>> ListAsync(CancellationToken cancellationToken = default);

    void Add(AppUser user);
}

/// <summary>Whether one-click role sign-in for the public demo is on (demo mode only).</summary>
public sealed record DemoSignInOptions(bool Enabled);

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(r => r.Email).NotEmpty().MaximumLength(AppUser.EmailMaxLength);
        RuleFor(r => r.Password).NotEmpty().MaximumLength(200);
    }
}

public sealed class AuthService(
    IUserRepository users,
    IPasswordHasher hasher,
    ITokenIssuer tokens,
    IUnitOfWork unitOfWork,
    IValidator<LoginRequest> validator,
    DemoSignInOptions demo,
    TimeProvider clock)
{
    /// <summary>
    /// Email + password sign-in. Unknown email, wrong password and disabled account all get the
    /// same answer, so the response does not reveal which accounts exist.
    /// </summary>
    public async Task<LoginResponse> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        await validator.EnsureValidAsync(request, ct);

        var user = await users.FindByEmailAsync(AppUser.NormalizeEmail(request.Email), ct);
        if (user is null || !user.IsActive || !hasher.Verify(user, request.Password))
        {
            throw new UnauthorizedException("Email or password is incorrect.");
        }

        return await SignInAsync(user, ct);
    }

    /// <summary>One-click sign-in as the demo user of a role. Refused outside demo mode.</summary>
    public async Task<LoginResponse> DemoLoginAsync(DemoLoginRequest request, CancellationToken ct = default)
    {
        if (!demo.Enabled)
        {
            throw new NotFoundException("Demo sign-in", request.Role);
        }

        if (!Enum.IsDefined(request.Role))
        {
            throw new ValidationException([new ValidationFailure(nameof(DemoLoginRequest.Role), "Unknown role.")]);
        }

        var user = await users.FirstActiveInRoleAsync(request.Role, ct)
            ?? throw new NotFoundException("Demo user for role", request.Role);
        return await SignInAsync(user, ct);
    }

    public async Task<IReadOnlyList<UserResponse>> ListUsersAsync(CancellationToken ct = default) =>
        (await users.ListAsync(ct)).Select(UserResponse.From).ToList();

    private async Task<LoginResponse> SignInAsync(AppUser user, CancellationToken ct)
    {
        user.RecordSignIn(clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);

        var token = tokens.Issue(user);
        return new LoginResponse(token.AccessToken, token.ExpiresAt, UserResponse.From(user));
    }
}
