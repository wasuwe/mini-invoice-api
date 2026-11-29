using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.JsonWebTokens;
using MiniInvoice.Api.Security;
using MiniInvoice.Application.Auth;

namespace MiniInvoice.Api.Controllers;

[ApiController]
[Route("api/v1/auth")]
[Produces("application/json")]
public sealed class AuthController(AuthService auth) : ControllerBase
{
    /// <summary>Signs in with email and password; returns a bearer token (send as <c>Authorization: Bearer ...</c>).</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType<LoginResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public Task<LoginResponse> Login(LoginRequest request, CancellationToken ct) => auth.LoginAsync(request, ct);

    /// <summary>Demo only: signs in as the sample user of a role (Admin, Accountant, Sales, Auditor).</summary>
    [HttpPost("demo-login")]
    [AllowAnonymous]
    [ProducesResponseType<LoginResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<LoginResponse> DemoLogin(DemoLoginRequest request, CancellationToken ct) => auth.DemoLoginAsync(request, ct);

    /// <summary>Who the token belongs to.</summary>
    [HttpGet("me")]
    [Authorize(Policies.Read)]
    public IActionResult Me() => Ok(new
    {
        id = User.FindFirstValue(JwtRegisteredClaimNames.Sub),
        name = User.FindFirstValue(JwtRegisteredClaimNames.Name),
        email = User.FindFirstValue(JwtRegisteredClaimNames.Email),
        role = User.FindFirstValue("role"),
    });

    [HttpGet("users")]
    [Authorize(Policies.Admin)]
    [ProducesResponseType<IReadOnlyList<UserResponse>>(StatusCodes.Status200OK)]
    public Task<IReadOnlyList<UserResponse>> Users(CancellationToken ct) => auth.ListUsersAsync(ct);
}
