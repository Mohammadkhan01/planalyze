using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using FarmOps.Api.Infrastructure;
using FarmOps.Application.Features.Farms;

namespace FarmOps.Api.Controllers;

[ApiController]
[Route("api/v1")]
[Produces("application/json")]
public sealed class FarmsController(IFarmService farms) : ControllerBase
{
    [HttpGet("farms")]
    [ProducesResponseType<IReadOnlyList<FarmDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListFarms(CancellationToken ct) => Ok(await farms.ListFarmsAsync(ct));

    [HttpPost("farms")]
    [Authorize(Policy = Policies.CanManageStructure)]
    [ProducesResponseType<FarmDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateFarm(FarmRequest request, CancellationToken ct) =>
        this.ToActionResult(await farms.CreateFarmAsync(request, ct), f => StatusCode(StatusCodes.Status201Created, f));

    [HttpPut("farms/{id:guid}")]
    [Authorize(Policy = Policies.CanManageStructure)]
    [ProducesResponseType<FarmDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateFarm(Guid id, FarmRequest request, CancellationToken ct) =>
        this.ToActionResult(await farms.UpdateFarmAsync(id, request, ct));

    [HttpGet("units")]
    [ProducesResponseType<IReadOnlyList<UnitDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListUnits([FromQuery] Guid? farmId, [FromQuery] bool includeArchived, CancellationToken ct) =>
        Ok(await farms.ListUnitsAsync(farmId, includeArchived, ct));

    [HttpPost("units")]
    [Authorize(Policy = Policies.CanManageStructure)]
    [ProducesResponseType<UnitDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateUnit(UnitRequest request, CancellationToken ct) =>
        this.ToActionResult(await farms.CreateUnitAsync(request, ct), u => StatusCode(StatusCodes.Status201Created, u));

    [HttpPut("units/{id:guid}")]
    [Authorize(Policy = Policies.CanManageStructure)]
    [ProducesResponseType<UnitDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateUnit(Guid id, UnitUpdateRequest request, CancellationToken ct) =>
        this.ToActionResult(await farms.UpdateUnitAsync(id, request, ct));

    [HttpPost("units/{id:guid}/archive")]
    [Authorize(Policy = Policies.CanManageStructure)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> ArchiveUnit(Guid id, CancellationToken ct) =>
        this.ToActionResult(await farms.ArchiveUnitAsync(id, ct));
}
