using Microsoft.Extensions.Logging;
using TaskFlow.Application.Abstractions;

namespace TaskFlow.Infrastructure.Ai;

/// <summary>Decorator: prefers the primary assistant, degrades to the fallback if it fails.</summary>
internal sealed class ResilientTaskAssistant(
    ITaskAssistant primary,
    ITaskAssistant fallback,
    ILogger<ResilientTaskAssistant> logger) : ITaskAssistant
{
    public string Name => primary.Name;

    public async Task<AssistantSuggestion> AnalyzeAsync(AssistantInput input, CancellationToken ct)
    {
        try
        {
            return await primary.AnalyzeAsync(input, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "AI provider {Provider} failed; using {Fallback} fallback.", primary.Name, fallback.Name);
            return await fallback.AnalyzeAsync(input, ct);
        }
    }
}
