using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using FarmOps.Api.Infrastructure;
using FarmOps.Application.Features.Cycles;
using FarmOps.Application.Features.Reports;
using FarmOps.Domain.Enums;

namespace FarmOps.Api.Controllers;

[ApiController]
[Route("api/v1/cycles")]
[Produces("application/json")]
public sealed class CyclesController(ICycleService cycles, IReportService reports) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<CycleDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] Guid? farmId, [FromQuery] CycleStatus? status, CancellationToken ct) =>
        Ok(await cycles.ListAsync(farmId, status, ct));

    [HttpGet("{id:guid}")]
    [ProducesResponseType<CycleDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct) => this.ToActionResult(await cycles.GetAsync(id, ct));

    /// <summary>Starts a cycle. A unit can run only one active cycle per enterprise type at a time.</summary>
    [HttpPost]
    [Authorize(Policy = Policies.CanManageStructure)]
    [ProducesResponseType<CycleDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Start(StartCycleRequest request, CancellationToken ct) =>
        this.ToActionResult(await cycles.StartAsync(request, ct), c => CreatedAtAction(nameof(Get), new { id = c.Id }, c));

    [HttpPost("{id:guid}/close")]
    [Authorize(Policy = Policies.CanManageStructure)]
    [ProducesResponseType<CycleDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Close(Guid id, CloseCycleRequest request, CancellationToken ct) =>
        this.ToActionResult(await cycles.CloseAsync(id, request, ct));

    /// <summary>Sets when the cycle is expected to end and what it is expected to sell for. Drives the projected profit.</summary>
    [HttpPut("{id:guid}/forecast")]
    [Authorize(Policy = Policies.CanManageStructure)]
    [ProducesResponseType<CycleDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> SetForecast(Guid id, ForecastRequest request, CancellationToken ct) =>
        this.ToActionResult(await cycles.SetForecastAsync(id, request, ct));

    /// <summary>Profit and loss for one cycle. Defaults to the cycle's whole life (to today if still active).</summary>
    [HttpGet("{id:guid}/pnl")]
    [Authorize(Policy = Policies.CanViewFinance)]
    [ProducesResponseType<CyclePnlDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Pnl(Guid id, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct) =>
        this.ToActionResult(await reports.CyclePnlAsync(id, from, to, ct));
}
