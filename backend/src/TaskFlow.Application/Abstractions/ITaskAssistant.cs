using TaskFlow.Domain.Enums;

namespace TaskFlow.Application.Abstractions;

public sealed record AssistantInput(string Title, string? Description, DateTime? DueDateUtc);

public sealed record AssistantSuggestion(
    string Summary,
    TaskPriority SuggestedPriority,
    IReadOnlyList<string> Subtasks,
    string Provider);

/// <summary>
/// Strategy abstraction for the AI feature. Implementations may call an LLM or run locally.
/// </summary>
public interface ITaskAssistant
{
    string Name { get; }
    Task<AssistantSuggestion> AnalyzeAsync(AssistantInput input, CancellationToken ct);
}
