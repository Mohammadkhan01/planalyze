using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using FarmOps.Api.Infrastructure;
using FarmOps.Application.Features.Reports;

namespace FarmOps.Api.Controllers;

[ApiController]
[Authorize(Policy = Policies.CanViewFinance)]
[Route("api/v1/reports")]
[Produces("application/json")]
public sealed class ReportsController(IReportService reports) : ControllerBase
{
    /// <summary>Farm profit and loss for a period (defaults to the current month so far).</summary>
    [HttpGet("farm-pnl")]
    [ProducesResponseType<FarmPnlDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> FarmPnl([FromQuery] Guid farmId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct) =>
        this.ToActionResult(await reports.FarmPnlAsync(farmId, from, to, ct));
}
