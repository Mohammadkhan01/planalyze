using System.ComponentModel.DataAnnotations;

namespace TaskFlow.Infrastructure.Ai;

public sealed class AiOptions
{
    public const string SectionName = "Ai";

    /// <summary>"Heuristic" (offline, default) or "OpenAI" (any OpenAI-compatible chat completions API).</summary>
    public string Provider { get; set; } = "Heuristic";

    public string? ApiKey { get; set; }
    public string BaseUrl { get; set; } = "https://api.openai.com/v1/";
    public string Model { get; set; } = "gpt-4o-mini";

    [Range(1, 120)] public int TimeoutSeconds { get; set; } = 20;

    public bool UseOpenAi =>
        string.Equals(Provider, "OpenAI", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(ApiKey);
}
