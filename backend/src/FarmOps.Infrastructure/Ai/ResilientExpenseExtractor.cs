using Microsoft.Extensions.Logging;
using FarmOps.Application.Abstractions;

namespace FarmOps.Infrastructure.Ai;

/// <summary>Decorator: prefers the primary extractor, degrades to the fallback if it fails or times out.</summary>
internal sealed class ResilientExpenseExtractor(
    IExpenseExtractor primary,
    IExpenseExtractor fallback,
    ILogger<ResilientExpenseExtractor> logger) : IExpenseExtractor
{
    public string Name => primary.Name;

    public async Task<RawExpenseDraft> ExtractAsync(string text, ExpenseExtractionContext context, CancellationToken ct)
    {
        try
        {
            return await primary.ExtractAsync(text, context, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "AI provider {Provider} failed; using {Fallback} fallback.", primary.Name, fallback.Name);
            return await fallback.ExtractAsync(text, context, ct);
        }
    }
}
