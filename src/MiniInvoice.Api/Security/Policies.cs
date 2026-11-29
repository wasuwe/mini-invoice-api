using Microsoft.AspNetCore.Authorization;
using MiniInvoice.Domain.Users;

namespace MiniInvoice.Api.Security;

/// <summary>
/// Authorization policies by job function. Every API endpoint needs a signed-in user (fallback
/// policy); these narrow who may change what.
/// </summary>
/// <remarks>
/// | Policy          | Admin | Accountant | Sales | Auditor |
/// |-----------------|:-----:|:----------:|:-----:|:-------:|
/// | Read            |   ✓   |     ✓      |   ✓   |    ✓    |
/// | ManageCustomers |   ✓   |     ✓      |   ✓   |         |
/// | ManageProducts  |   ✓   |            |       |         |
/// | EditDrafts      |   ✓   |     ✓      |   ✓   |         |
/// | Accounting      |   ✓   |     ✓      |       |         |
/// | Reports         |   ✓   |     ✓      |       |    ✓    |
/// | Admin           |   ✓   |            |       |         |
/// </remarks>
public static class Policies
{
    public const string Read = nameof(Read);
    public const string ManageCustomers = nameof(ManageCustomers);
    public const string ManageProducts = nameof(ManageProducts);
    public const string EditDrafts = nameof(EditDrafts);
    public const string Accounting = nameof(Accounting);
    public const string Reports = nameof(Reports);
    public const string Admin = nameof(Admin);

    public static void Configure(AuthorizationOptions options)
    {
        // Anything not explicitly opened up ([AllowAnonymous]) needs a signed-in user.
        options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();

        Add(options, Read, UserRole.Admin, UserRole.Accountant, UserRole.Sales, UserRole.Auditor);
        Add(options, ManageCustomers, UserRole.Admin, UserRole.Accountant, UserRole.Sales);
        Add(options, ManageProducts, UserRole.Admin);
        Add(options, EditDrafts, UserRole.Admin, UserRole.Accountant, UserRole.Sales);
        Add(options, Accounting, UserRole.Admin, UserRole.Accountant);
        Add(options, Reports, UserRole.Admin, UserRole.Accountant, UserRole.Auditor);
        Add(options, Admin, UserRole.Admin);
    }

    private static void Add(AuthorizationOptions options, string name, params UserRole[] roles) =>
        options.AddPolicy(name, p => p.RequireAuthenticatedUser().RequireRole(roles.Select(r => r.ToString())));
}
