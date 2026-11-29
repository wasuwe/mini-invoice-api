using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniInvoice.Api.Security;
using MiniInvoice.Application.Settings;

namespace MiniInvoice.Api.Controllers;

[ApiController]
[Route("api/v1/settings")]
[Produces("application/json")]
public sealed class SettingsController(SettingsService settings) : ControllerBase
{
    /// <summary>Company profile (seller on documents) and the approval policy.</summary>
    [HttpGet]
    [Authorize(Policies.Read)]
    [ProducesResponseType<SettingsResponse>(StatusCodes.Status200OK)]
    public Task<SettingsResponse> Get(CancellationToken ct) => settings.GetAsync(ct);

    /// <summary>Updates the company profile printed on new and re-printed documents. Admin only.</summary>
    [HttpPut("company")]
    [Authorize(Policies.Admin)]
    [ProducesResponseType<CompanyProfileData>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<CompanyProfileData> UpdateCompany(CompanyProfileData request, CancellationToken ct) =>
        settings.UpdateCompanyAsync(request, ct);
}
