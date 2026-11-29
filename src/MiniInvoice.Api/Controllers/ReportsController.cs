using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniInvoice.Api.Security;
using MiniInvoice.Application.Reports;

namespace MiniInvoice.Api.Controllers;

[ApiController]
[Route("api/v1/reports")]
public sealed class ReportsController(SalesTaxReportService salesTax, DashboardService dashboard) : ControllerBase
{
    /// <summary>Home-page figures: sales this and last month, receivables, overdue, aging, 6-month trend, top balances.</summary>
    [HttpGet("/api/v1/dashboard")]
    [Authorize(Policies.Read)]
    [ProducesResponseType<DashboardResponse>(StatusCodes.Status200OK)]
    public Task<DashboardResponse> Dashboard(CancellationToken ct) => dashboard.BuildAsync(ct);

    /// <summary>Customer statement (รายการเดินบัญชีลูกหนี้) with a running balance.</summary>
    [HttpGet("/api/v1/customers/{customerId:guid}/statement")]
    [Authorize(Policies.Read)]
    [ProducesResponseType<CustomerStatement>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<CustomerStatement> Statement(Guid customerId, CancellationToken ct) => dashboard.StatementAsync(customerId, ct);

    /// <summary>
    /// Monthly sales tax report (รายงานภาษีขาย). <c>period</c> is yyyyMM in Thai time.
    /// <c>format=csv</c> returns a UTF-8 CSV (with BOM, so Excel shows Thai correctly).
    /// </summary>
    [HttpGet("sales-tax")]
    [Authorize(Policies.Reports)]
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
