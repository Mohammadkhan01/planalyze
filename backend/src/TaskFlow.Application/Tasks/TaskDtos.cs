using System.ComponentModel.DataAnnotations;
using TaskFlow.Domain.Entities;
using TaskFlow.Domain.Enums;

namespace TaskFlow.Application.Tasks;

public sealed record CreateTaskRequest(
    [Required, StringLength(TaskItem.MaxTitleLength, MinimumLength = 1)] string Title,
    [StringLength(TaskItem.MaxDescriptionLength)] string? Description,
    [EnumDataType(typeof(TaskPriority))] TaskPriority Priority = TaskPriority.Medium,
    DateTime? DueDateUtc = null);

public sealed record UpdateTaskRequest(
    [Required, StringLength(TaskItem.MaxTitleLength, MinimumLength = 1)] string Title,
    [StringLength(TaskItem.MaxDescriptionLength)] string? Description,
    [EnumDataType(typeof(TaskPriority))] TaskPriority Priority,
    DateTime? DueDateUtc);

public sealed record ChangeStatusRequest([EnumDataType(typeof(TaskItemStatus))] TaskItemStatus Status);

public sealed record AddSubtaskRequest([Required, StringLength(200, MinimumLength = 1)] string Title);

public sealed record ToggleSubtaskRequest(bool IsDone);

public sealed record SubtaskDto(Guid Id, string Title, bool IsDone);

public sealed record TaskDto(
    Guid Id,
    string Title,
    string? Description,
    TaskItemStatus Status,
    TaskPriority Priority,
    DateTime? DueDateUtc,
    string? AiSummary,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    IReadOnlyList<SubtaskDto> Subtasks);

public sealed record TaskQuery(
    TaskItemStatus? Status = null,
    TaskPriority? Priority = null,
    string? Search = null,
    int Page = 1,
    int PageSize = 20)
{
    public const int MaxPageSize = 100;

    public TaskQuery Normalized() => this with
    {
        Page = Math.Max(1, Page),
        PageSize = Math.Clamp(PageSize, 1, MaxPageSize),
        Search = string.IsNullOrWhiteSpace(Search) ? null : Search.Trim()
    };
}

public sealed record TaskStatsDto(int Todo, int InProgress, int Done, int Overdue);

public static class TaskMappings
{
    public static TaskDto ToDto(this TaskItem t) => new(
        t.Id, t.Title, t.Description, t.Status, t.Priority, t.DueDateUtc, t.AiSummary,
        t.CreatedAtUtc, t.UpdatedAtUtc,
        t.Subtasks.OrderBy(s => s.CreatedAtUtc).Select(s => new SubtaskDto(s.Id, s.Title, s.IsDone)).ToList());
}
