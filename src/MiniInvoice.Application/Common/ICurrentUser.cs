namespace MiniInvoice.Application.Common;

/// <summary>Who is making the current request (from the access token), for the audit trail.</summary>
public interface ICurrentUser
{
    /// <summary>Null when nobody is signed in (startup seeding, background work).</summary>
    Guid? UserId { get; }

    /// <summary>Display name for the audit trail; "system" when nobody is signed in.</summary>
    string Name { get; }
}

/// <summary>Used where there is no request: seeding, background jobs, tests.</summary>
public sealed class SystemUser : ICurrentUser
{
    public Guid? UserId => null;

    public string Name => "system";
}

/// <summary>The caller is not signed in or the credentials are wrong. Mapped to HTTP 401.</summary>
public sealed class UnauthorizedException(string message) : Exception(message);
