using TaskFlow.Application.Abstractions;
using TaskFlow.Domain.Enums;
using TaskFlow.Infrastructure.Ai;

namespace TaskFlow.Tests.Unit;

public sealed class HeuristicTaskAssistantTests
{
    private sealed class FixedClock(DateTime now) : IClock
    {
        public DateTime UtcNow => now;
    }

    private static readonly DateTime Now = new(2026, 1, 10, 9, 0, 0, DateTimeKind.Utc);
    private readonly HeuristicTaskAssistant _sut = new(new FixedClock(Now));

    [Theory]
    [InlineData("Fix ASAP: login outage", null, TaskPriority.Urgent)]
    [InlineData("Prepare slides", "+12h", TaskPriority.Urgent)]
    [InlineData("Prepare slides", "+2d", TaskPriority.High)]
    [InlineData("Prepare slides", "+30d", TaskPriority.Medium)]
    [InlineData("Maybe reorganise shelf", null, TaskPriority.Low)]
    [InlineData("Ship the release", null, TaskPriority.High)]
    public async Task Priority_is_inferred(string title, string? due, TaskPriority expected)
    {
        DateTime? dueDate = due switch
        {
            null => null,
            _ when due.EndsWith('h') => Now.AddHours(int.Parse(due[1..^1])),
            _ => Now.AddDays(int.Parse(due[1..^1]))
        };

        var result = await _sut.AnalyzeAsync(new AssistantInput(title, null, dueDate), default);
        Assert.Equal(expected, result.SuggestedPriority);
    }

    [Fact]
    public async Task Uses_checklist_lines_from_description_as_subtasks()
    {
        var description = "Need to do:\n- Book venue\n- Send invites\n1. Order food";
        var result = await _sut.AnalyzeAsync(new AssistantInput("Party", description, null), default);

        Assert.Equal(["Book venue", "Send invites", "Order food"], result.Subtasks);
    }

    [Fact]
    public async Task Generates_default_steps_when_no_checklist()
    {
        var result = await _sut.AnalyzeAsync(new AssistantInput("Write blog post", "Just a paragraph of text.", null), default);

        Assert.InRange(result.Subtasks.Count, 3, 8);
        Assert.Contains("Write blog post", result.Subtasks[0]);
        Assert.Equal("heuristic", result.Provider);
    }
}
