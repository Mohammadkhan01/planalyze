using System.Text.RegularExpressions;
using TaskFlow.Application.Abstractions;
using TaskFlow.Domain.Enums;

namespace TaskFlow.Infrastructure.Ai;

/// <summary>
/// Deterministic, offline assistant. Keeps the feature usable with no API key and
/// acts as the safety net when the remote model is unavailable.
/// </summary>
internal sealed partial class HeuristicTaskAssistant(IClock clock) : ITaskAssistant
{
    private static readonly string[] UrgentWords = ["urgent", "asap", "immediately", "critical", "outage", "blocker", "production down"];
    private static readonly string[] HighWords = ["important", "deadline", "customer", "security", "bug", "fix", "release", "launch"];
    private static readonly string[] LowWords = ["someday", "nice to have", "maybe", "optional", "cleanup", "low priority"];

    public string Name => "heuristic";

    public Task<AssistantSuggestion> AnalyzeAsync(AssistantInput input, CancellationToken ct)
    {
        var text = $"{input.Title} {input.Description}".ToLowerInvariant();
        var priority = DeterminePriority(text, input.DueDateUtc);
        var subtasks = BuildSubtasks(input, text);
        var summary = BuildSummary(input, priority, subtasks.Count);

        return Task.FromResult(new AssistantSuggestion(summary, priority, subtasks, Name));
    }

    private TaskPriority DeterminePriority(string text, DateTime? due)
    {
        if (UrgentWords.Any(text.Contains)) return TaskPriority.Urgent;

        if (due is { } d)
        {
            var remaining = d - clock.UtcNow;
            if (remaining <= TimeSpan.FromDays(1)) return TaskPriority.Urgent;
            if (remaining <= TimeSpan.FromDays(3)) return TaskPriority.High;
        }

        if (HighWords.Any(text.Contains)) return TaskPriority.High;
        if (LowWords.Any(text.Contains)) return TaskPriority.Low;
        return TaskPriority.Medium;
    }

    private static List<string> BuildSubtasks(AssistantInput input, string lowerText)
    {
        var steps = new List<string>();

        if (!string.IsNullOrWhiteSpace(input.Description))
        {
            foreach (var line in input.Description.Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries))
            {
                var cleaned = ListMarker().Replace(line, "").Trim();
                if (cleaned.Length is >= 3 and <= 200 && (line.TrimStart().Length != line.Length || ListMarker().IsMatch(line)))
                    steps.Add(cleaned);
            }
        }

        if (steps.Count == 0)
        {
            var topic = input.Title.Trim().TrimEnd('.');
            steps.Add($"Clarify scope and success criteria for \"{topic}\"");
            steps.Add(lowerText.Contains("bug") || lowerText.Contains("fix")
                ? "Reproduce the issue and identify the root cause"
                : "Break the work into concrete steps and gather what you need");
            steps.Add("Do the main work");
            steps.Add("Review the result and fix any gaps");
            steps.Add("Share the outcome and close the task");
        }

        return steps.Distinct(StringComparer.OrdinalIgnoreCase).Take(8).ToList();
    }

    private static string BuildSummary(AssistantInput input, TaskPriority priority, int steps)
    {
        var due = input.DueDateUtc is { } d ? $" Due {d:MMM d}." : "";
        return $"{input.Title.Trim().TrimEnd('.')}: suggested priority {priority}, split into {steps} steps.{due}";
    }

    [GeneratedRegex(@"^\s*(?:[-*•]|\d+[.)])\s*")]
    private static partial Regex ListMarker();
}
