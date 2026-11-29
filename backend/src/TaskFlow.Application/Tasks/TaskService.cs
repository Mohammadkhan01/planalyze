using TaskFlow.Application.Abstractions;
using TaskFlow.Application.Common;
using TaskFlow.Domain.Entities;
using TaskFlow.Domain.Enums;

namespace TaskFlow.Application.Tasks;

public interface ITaskService
{
    Task<Result<PagedResult<TaskDto>>> ListAsync(TaskQuery query, CancellationToken ct);
    Task<Result<TaskDto>> GetAsync(Guid id, CancellationToken ct);
    Task<Result<TaskDto>> CreateAsync(CreateTaskRequest request, CancellationToken ct);
    Task<Result<TaskDto>> UpdateAsync(Guid id, UpdateTaskRequest request, CancellationToken ct);
    Task<Result<TaskDto>> ChangeStatusAsync(Guid id, ChangeStatusRequest request, CancellationToken ct);
    Task<Result> DeleteAsync(Guid id, CancellationToken ct);
    Task<Result<TaskDto>> AddSubtaskAsync(Guid id, AddSubtaskRequest request, CancellationToken ct);
    Task<Result<TaskDto>> ToggleSubtaskAsync(Guid id, Guid subtaskId, ToggleSubtaskRequest request, CancellationToken ct);
    Task<Result<TaskDto>> RemoveSubtaskAsync(Guid id, Guid subtaskId, CancellationToken ct);
    Task<TaskStatsDto> GetStatsAsync(CancellationToken ct);
}

public sealed class TaskService(
    ITaskRepository tasks,
    IUnitOfWork uow,
    ICurrentUser currentUser,
    IClock clock) : ITaskService
{
    private static readonly Error NotFound = Errors.NotFound("Task not found.");
    private static readonly Error SubtaskNotFound = Errors.NotFound("Subtask not found.");

    public async Task<Result<PagedResult<TaskDto>>> ListAsync(TaskQuery query, CancellationToken ct)
    {
        var page = await tasks.SearchAsync(currentUser.UserId, query.Normalized(), ct);
        var dtos = page.Items.Select(t => t.ToDto()).ToList();
        return Result<PagedResult<TaskDto>>.Success(new PagedResult<TaskDto>(dtos, page.Page, page.PageSize, page.TotalCount));
    }

    public async Task<Result<TaskDto>> GetAsync(Guid id, CancellationToken ct)
    {
        var task = await tasks.GetOwnedAsync(currentUser.UserId, id, ct);
        return task is null ? NotFound : Result<TaskDto>.Success(task.ToDto());
    }

    public async Task<Result<TaskDto>> CreateAsync(CreateTaskRequest request, CancellationToken ct)
    {
        var task = new TaskItem(currentUser.UserId, request.Title, request.Description, request.Priority, NormalizeDue(request.DueDateUtc));
        await tasks.AddAsync(task, ct);
        await uow.SaveChangesAsync(ct);
        return Result<TaskDto>.Success(task.ToDto());
    }

    public Task<Result<TaskDto>> UpdateAsync(Guid id, UpdateTaskRequest request, CancellationToken ct) =>
        MutateAsync(id, t => { t.Update(request.Title, request.Description, request.Priority, NormalizeDue(request.DueDateUtc)); return true; }, ct);

    public Task<Result<TaskDto>> ChangeStatusAsync(Guid id, ChangeStatusRequest request, CancellationToken ct) =>
        MutateAsync(id, t => { t.ChangeStatus(request.Status); return true; }, ct);

    public async Task<Result> DeleteAsync(Guid id, CancellationToken ct)
    {
        var task = await tasks.GetOwnedAsync(currentUser.UserId, id, ct);
        if (task is null) return Result.Failure(NotFound);

        tasks.Remove(task);
        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }

    public Task<Result<TaskDto>> AddSubtaskAsync(Guid id, AddSubtaskRequest request, CancellationToken ct) =>
        MutateAsync(id, t => { t.AddSubtask(request.Title); return true; }, ct);

    public Task<Result<TaskDto>> ToggleSubtaskAsync(Guid id, Guid subtaskId, ToggleSubtaskRequest request, CancellationToken ct) =>
        MutateAsync(id, t => t.ToggleSubtask(subtaskId, request.IsDone), ct, SubtaskNotFound);

    public Task<Result<TaskDto>> RemoveSubtaskAsync(Guid id, Guid subtaskId, CancellationToken ct) =>
        MutateAsync(id, t => t.RemoveSubtask(subtaskId), ct, SubtaskNotFound);

    public async Task<TaskStatsDto> GetStatsAsync(CancellationToken ct)
    {
        var userId = currentUser.UserId;
        var counts = await tasks.CountByStatusAsync(userId, ct);
        var overdue = await tasks.CountOverdueAsync(userId, clock.UtcNow, ct);
        return new TaskStatsDto(
            counts.GetValueOrDefault(TaskItemStatus.Todo),
            counts.GetValueOrDefault(TaskItemStatus.InProgress),
            counts.GetValueOrDefault(TaskItemStatus.Done),
            overdue);
    }

    private async Task<Result<TaskDto>> MutateAsync(Guid id, Func<TaskItem, bool> mutation, CancellationToken ct, Error? failure = null)
    {
        var task = await tasks.GetOwnedAsync(currentUser.UserId, id, ct);
        if (task is null) return NotFound;

        if (!mutation(task))
            return failure ?? NotFound;

        await uow.SaveChangesAsync(ct);
        return Result<TaskDto>.Success(task.ToDto());
    }

    private static DateTime? NormalizeDue(DateTime? due) => due?.Kind switch
    {
        null => null,
        DateTimeKind.Local => due.Value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(due.Value, DateTimeKind.Utc)
    };
}
