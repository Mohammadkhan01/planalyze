using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using FarmOps.Api.Infrastructure;
using FarmOps.Application.Features.Livestock;

namespace FarmOps.Api.Controllers;

[ApiController]
[Route("api/v1/livestock")]
[Produces("application/json")]
public sealed class LivestockController(ILivestockService livestock) : ControllerBase
{
    /// <summary>Records a birth, purchase, death, sale or loss. Any role can; a sale price is optional and creates a sale.</summary>
    [HttpPost("events")]
    [ProducesResponseType<LivestockEventDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Create(CreateLivestockEventRequest request, CancellationToken ct) =>
        this.ToActionResult(await livestock.CreateAsync(request, ct), e => StatusCode(StatusCodes.Status201Created, e));

    [HttpGet("events")]
    [ProducesResponseType<IReadOnlyList<LivestockEventDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] Guid? farmId, [FromQuery] Guid? cycleId, [FromQuery] int days = 30, CancellationToken ct = default) =>
        this.ToActionResult(await livestock.ListAsync(farmId, cycleId, days, ct));

    /// <summary>Current head count and mortality for every running livestock cycle.</summary>
    [HttpGet("summary")]
    [ProducesResponseType<IReadOnlyList<LivestockSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Summary([FromQuery] Guid farmId, CancellationToken ct) =>
        this.ToActionResult(await livestock.SummaryAsync(farmId, ct));

    [HttpDelete("events/{id:guid}")]
    [Authorize(Policy = Policies.CanManageStructure)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct) =>
        this.ToActionResult(await livestock.DeleteAsync(id, ct));
}
