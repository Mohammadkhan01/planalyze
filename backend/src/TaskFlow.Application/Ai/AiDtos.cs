using System.ComponentModel.DataAnnotations;
using TaskFlow.Application.Tasks;
using TaskFlow.Domain.Entities;
using TaskFlow.Domain.Enums;

namespace TaskFlow.Application.Ai;

public sealed record AnalyzeTaskRequest(
    [Required, StringLength(TaskItem.MaxTitleLength, MinimumLength = 1)] string Title,
    [StringLength(TaskItem.MaxDescriptionLength)] string? Description,
    DateTime? DueDateUtc = null);

public sealed record TaskSuggestionDto(
    string Summary,
    TaskPriority SuggestedPriority,
    IReadOnlyList<string> Subtasks,
    string Provider);

public sealed record BreakdownResultDto(TaskDto Task, TaskSuggestionDto Suggestion, int AddedSubtasks);
