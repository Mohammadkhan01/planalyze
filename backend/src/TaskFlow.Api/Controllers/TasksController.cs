using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaskFlow.Api.Infrastructure;
using TaskFlow.Application.Common;
using TaskFlow.Application.Tasks;
using TaskFlow.Domain.Enums;

namespace TaskFlow.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/tasks")]
[Produces("application/json")]
public sealed class TasksController(ITaskService tasks) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<PagedResult<TaskDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromQuery] TaskItemStatus? status,
        [FromQuery] TaskPriority? priority,
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default) =>
        this.ToActionResult(await tasks.ListAsync(new TaskQuery(status, priority, search, page, pageSize), ct));

    [HttpGet("stats")]
    [ProducesResponseType<TaskStatsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Stats(CancellationToken ct) => Ok(await tasks.GetStatsAsync(ct));

    [HttpGet("{id:guid}", Name = "GetTask")]
    [ProducesResponseType<TaskDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct) =>
        this.ToActionResult(await tasks.GetAsync(id, ct));

    [HttpPost]
    [ProducesResponseType<TaskDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(CreateTaskRequest request, CancellationToken ct) =>
        this.ToActionResult(await tasks.CreateAsync(request, ct),
            t => CreatedAtRoute("GetTask", new { id = t.Id }, t));

    [HttpPut("{id:guid}")]
    [ProducesResponseType<TaskDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(Guid id, UpdateTaskRequest request, CancellationToken ct) =>
        this.ToActionResult(await tasks.UpdateAsync(id, request, ct));

    [HttpPatch("{id:guid}/status")]
    [ProducesResponseType<TaskDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ChangeStatus(Guid id, ChangeStatusRequest request, CancellationToken ct) =>
        this.ToActionResult(await tasks.ChangeStatusAsync(id, request, ct));

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct) =>
        this.ToActionResult(await tasks.DeleteAsync(id, ct));

    [HttpPost("{id:guid}/subtasks")]
    [ProducesResponseType<TaskDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> AddSubtask(Guid id, AddSubtaskRequest request, CancellationToken ct) =>
        this.ToActionResult(await tasks.AddSubtaskAsync(id, request, ct));

    [HttpPatch("{id:guid}/subtasks/{subtaskId:guid}")]
    [ProducesResponseType<TaskDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ToggleSubtask(Guid id, Guid subtaskId, ToggleSubtaskRequest request, CancellationToken ct) =>
        this.ToActionResult(await tasks.ToggleSubtaskAsync(id, subtaskId, request, ct));

    [HttpDelete("{id:guid}/subtasks/{subtaskId:guid}")]
    [ProducesResponseType<TaskDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RemoveSubtask(Guid id, Guid subtaskId, CancellationToken ct) =>
        this.ToActionResult(await tasks.RemoveSubtaskAsync(id, subtaskId, ct));
}
