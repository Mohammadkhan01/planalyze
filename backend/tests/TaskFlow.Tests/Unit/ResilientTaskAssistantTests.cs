using Microsoft.Extensions.Logging.Abstractions;
using TaskFlow.Application.Abstractions;
using TaskFlow.Domain.Enums;
using TaskFlow.Infrastructure.Ai;

namespace TaskFlow.Tests.Unit;

public sealed class ResilientTaskAssistantTests
{
    private sealed class StubAssistant(string name, Func<AssistantSuggestion> factory) : ITaskAssistant
    {
        public string Name => name;
        public int Calls { get; private set; }

        public Task<AssistantSuggestion> AnalyzeAsync(AssistantInput input, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(factory());
        }
    }

    private static AssistantSuggestion Suggestion(string provider) =>
        new("summary", TaskPriority.Medium, ["a"], provider);

    private static readonly AssistantInput Input = new("t", null, null);

    [Fact]
    public async Task Returns_primary_result_when_it_succeeds()
    {
        var primary = new StubAssistant("primary", () => Suggestion("primary"));
        var fallback = new StubAssistant("fallback", () => Suggestion("fallback"));
        var sut = new ResilientTaskAssistant(primary, fallback, NullLogger<ResilientTaskAssistant>.Instance);

        var result = await sut.AnalyzeAsync(Input, default);

        Assert.Equal("primary", result.Provider);
        Assert.Equal(0, fallback.Calls);
    }

    [Fact]
    public async Task Falls_back_when_primary_throws()
    {
        var primary = new StubAssistant("primary", () => throw new HttpRequestException("boom"));
        var fallback = new StubAssistant("fallback", () => Suggestion("fallback"));
        var sut = new ResilientTaskAssistant(primary, fallback, NullLogger<ResilientTaskAssistant>.Instance);

        var result = await sut.AnalyzeAsync(Input, default);

        Assert.Equal("fallback", result.Provider);
        Assert.Equal(1, fallback.Calls);
    }
}
