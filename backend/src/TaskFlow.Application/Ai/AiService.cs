using TaskFlow.Application.Abstractions;
using TaskFlow.Application.Common;
using TaskFlow.Application.Tasks;

namespace TaskFlow.Application.Ai;

public interface IAiService
{
    Task<Result<TaskSuggestionDto>> AnalyzeAsync(AnalyzeTaskRequest request, CancellationToken ct);
    Task<Result<BreakdownResultDto>> BreakdownTaskAsync(Guid taskId, CancellationToken ct);
}

public sealed class AiService(
    ITaskAssistant assistant,
    ITaskRepository tasks,
    IUnitOfWork uow,
    ICurrentUser currentUser) : IAiService
{
    private const int MaxSubtasksPerTask = 25;

    public async Task<Result<TaskSuggestionDto>> AnalyzeAsync(AnalyzeTaskRequest request, CancellationToken ct)
    {
        var suggestion = await assistant.AnalyzeAsync(new AssistantInput(request.Title, request.Description, request.DueDateUtc), ct);
        return Result<TaskSuggestionDto>.Success(ToDto(suggestion));
    }

    public async Task<Result<BreakdownResultDto>> BreakdownTaskAsync(Guid taskId, CancellationToken ct)
    {
        var task = await tasks.GetOwnedAsync(currentUser.UserId, taskId, ct);
        if (task is null) return Errors.NotFound("Task not found.");

        var suggestion = await assistant.AnalyzeAsync(new AssistantInput(task.Title, task.Description, task.DueDateUtc), ct);

        var existing = task.Subtasks.Select(s => s.Title).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var added = 0;
        foreach (var title in suggestion.Subtasks)
        {
            if (task.Subtasks.Count >= MaxSubtasksPerTask) break;
            if (!existing.Add(title)) continue;
            task.AddSubtask(title);
            added++;
        }

        task.SetAiSummary(suggestion.Summary);
        await uow.SaveChangesAsync(ct);

        return Result<BreakdownResultDto>.Success(new BreakdownResultDto(task.ToDto(), ToDto(suggestion), added));
    }

    private static TaskSuggestionDto ToDto(AssistantSuggestion s) =>
        new(s.Summary, s.SuggestedPriority, s.Subtasks, s.Provider);
}
