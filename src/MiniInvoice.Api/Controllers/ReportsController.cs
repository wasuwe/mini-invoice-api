using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniInvoice.Api.Security;
using MiniInvoice.Application.Reports;

namespace MiniInvoice.Api.Controllers;

[ApiController]
[Authorize(Policies.Reports)]
[Route("api/v1/reports")]
public sealed class ReportsController(SalesTaxReportService salesTax) : ControllerBase
{
    /// <summary>
    /// Monthly sales tax report (รายงานภาษีขาย). <c>period</c> is yyyyMM in Thai time.
    /// <c>format=csv</c> returns a UTF-8 CSV (with BOM, so Excel shows Thai correctly).
    /// </summary>
    [HttpGet("sales-tax")]
    [ProducesResponseType<SalesTaxReport>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, "text/csv")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> SalesTax([FromQuery] string? period, [FromQuery] string? format, CancellationToken ct)
    {
        var report = await salesTax.BuildAsync(period, ct);

        if (string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase))
        {
            return File(SalesTaxReportService.ToCsv(report), "text/csv; charset=utf-8", $"sales-tax-{report.Period}.csv");
        }

        return Ok(report);
    }
}
