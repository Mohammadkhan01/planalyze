using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using FarmOps.Api.Infrastructure;
using FarmOps.Application.Features.Routine;

namespace FarmOps.Api.Controllers;

[ApiController]
[Route("api/v1/routine")]
[Produces("application/json")]
public sealed class RoutineController(IRoutineService routine) : ControllerBase
{
    [HttpGet("tasks")]
    [ProducesResponseType<IReadOnlyList<RoutineTaskDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Tasks([FromQuery] Guid farmId, CancellationToken ct) =>
        this.ToActionResult(await routine.ListTasksAsync(farmId, ct));

    [HttpPost("tasks")]
    [Authorize(Policy = Policies.CanManageStructure)]
    [ProducesResponseType<RoutineTaskDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(RoutineTaskRequest request, CancellationToken ct) =>
        this.ToActionResult(await routine.CreateTaskAsync(request, ct), t => StatusCode(StatusCodes.Status201Created, t));

    [HttpPut("tasks/{id:guid}")]
    [Authorize(Policy = Policies.CanManageStructure)]
    [ProducesResponseType<RoutineTaskDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, RoutineTaskUpdateRequest request, CancellationToken ct) =>
        this.ToActionResult(await routine.UpdateTaskAsync(id, request, ct));

    [HttpDelete("tasks/{id:guid}")]
    [Authorize(Policy = Policies.CanManageStructure)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Retire(Guid id, CancellationToken ct) =>
        this.ToActionResult(await routine.RetireTaskAsync(id, ct));

    [HttpPost("tasks/starter")]
    [Authorize(Policy = Policies.CanManageStructure)]
    [ProducesResponseType<IReadOnlyList<RoutineTaskDto>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Starter([FromQuery] Guid farmId, CancellationToken ct) =>
        this.ToActionResult(await routine.CreateStarterAsync(farmId, ct), t => StatusCode(StatusCodes.Status201Created, t));

    [HttpGet("day")]
    [ProducesResponseType<RoutineDayDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Day([FromQuery] Guid farmId, [FromQuery] DateOnly? date, CancellationToken ct) =>
        this.ToActionResult(await routine.DayAsync(farmId, date, ct));

    [HttpPut("tasks/{taskId:guid}/completions/{date}")]
    [ProducesResponseType<RoutineItemDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetCompletion(Guid taskId, DateOnly date, CompletionRequest request, CancellationToken ct) =>
        this.ToActionResult(await routine.SetCompletionAsync(taskId, date, request.Done, ct));

    [HttpGet("history")]
    [Authorize(Policy = Policies.CanViewFinance)]
    [ProducesResponseType<IReadOnlyList<RoutineHistoryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> History([FromQuery] Guid farmId, [FromQuery] int days = 7, CancellationToken ct = default) =>
        this.ToActionResult(await routine.HistoryAsync(farmId, days, ct));
}
