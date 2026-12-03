using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using FarmOps.Api.Infrastructure;
using FarmOps.Application.Features.Reports;

namespace FarmOps.Api.Controllers;

[ApiController]
[Authorize(Policy = Policies.CanViewFinance)]
[Route("api/v1/reports")]
[Produces("application/json")]
public sealed class ReportsController(IReportService reports, IPerformanceService performance) : ControllerBase
{
    /// <summary>Farm profit and loss for a period (defaults to the current month so far).</summary>
    [HttpGet("farm-pnl")]
    [ProducesResponseType<FarmPnlDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> FarmPnl([FromQuery] Guid farmId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct) =>
        this.ToActionResult(await reports.FarmPnlAsync(farmId, from, to, ct));

    /// <summary>The day's running cost, the last 14 days, and a projected profit for every running cycle.</summary>
    [HttpGet("daily-operations")]
    [ProducesResponseType<DailyOperationsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DailyOperations([FromQuery] Guid farmId, [FromQuery] DateOnly? date, CancellationToken ct) =>
        this.ToActionResult(await reports.DailyOperationsAsync(farmId, date, ct));

    /// <summary>For every batch on the farm: deaths, cost, feed used, feed conversion and the cost of each kg, egg or litre produced.</summary>
    [HttpGet("batch-performance")]
    [ProducesResponseType<IReadOnlyList<BatchPerformanceDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> BatchPerformance([FromQuery] Guid farmId, CancellationToken ct) =>
        this.ToActionResult(await performance.BatchesAsync(farmId, ct));
}
