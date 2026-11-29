using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using FarmOps.Application.Abstractions;
using FarmOps.Domain.Enums;

namespace FarmOps.Infrastructure.Ai;

/// <summary>Calls an OpenAI-compatible chat completions endpoint. Its output is untrusted and parsed leniently.</summary>
internal sealed class OpenAiExpenseExtractor(HttpClient http, IOptions<AiOptions> options) : IExpenseExtractor
{
    private readonly AiOptions _options = options.Value;

    public string Name => "openai";

    public async Task<RawExpenseDraft> ExtractAsync(string text, ExpenseExtractionContext context, CancellationToken ct)
    {
        var input = new
        {
            text,
            today = context.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            categories = context.Categories,
            farms = context.Farms.Select(f => new { id = f.Id, name = f.Name }),
            units = context.Units.Select(u => new { id = u.Id, farmId = u.FarmId, name = u.Name, type = u.Type.ToString() }),
            cycles = context.ActiveCycles.Select(c => new { id = c.Id, unitId = c.UnitId, name = c.Name, enterprise = c.Enterprise.ToString() })
        };

        var payload = new
        {
            model = _options.Model,
            temperature = 0,
            response_format = new { type = "json_object" },
            messages = new object[]
            {
                new { role = "system", content = ExpenseExtractionPrompt.System },
                new { role = "user", content = JsonSerializer.Serialize(input) }
            }
        };

        using var response = await http.PostAsJsonAsync("chat/completions", payload, ct);
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<ChatResponse>(ct)
                   ?? throw new InvalidOperationException("Empty AI response.");
        var content = body.Choices?.FirstOrDefault()?.Message?.Content
                      ?? throw new InvalidOperationException("AI response had no content.");

        using var doc = JsonDocument.Parse(content);
        if (doc.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidOperationException("AI reply was not a JSON object.");
        return Map(doc.RootElement);
    }

    internal static RawExpenseDraft Map(JsonElement root)
    {
        var confidence = new Dictionary<string, double>();
        if (root.TryGetProperty("confidence", out var conf) && conf.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in conf.EnumerateObject())
                if (p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetDouble(out var d)) confidence[p.Name] = d;
        }

        return new RawExpenseDraft(
            Decimal(root, "amount"), Str(root, "category"),
            Enum<ExpenseScope>(root, "scope"), Enum<EnterpriseType>(root, "enterprise"),
            Guid_(root, "farmId"), Guid_(root, "unitId"), Guid_(root, "cycleId"),
            Date(root, "date"), Date(root, "coverageStart"), Date(root, "coverageEnd"),
            Enum<ExpenseNature>(root, "nature"), Str(root, "vendor"), Str(root, "note"), confidence, "openai");
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static decimal? Decimal(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out var d) ? d : null;

    private static Guid? Guid_(JsonElement e, string name) =>
        Guid.TryParse(Str(e, name), out var g) ? g : null;

    private static DateOnly? Date(JsonElement e, string name) =>
        DateOnly.TryParseExact(Str(e, name), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    private static T? Enum<T>(JsonElement e, string name) where T : struct, Enum =>
        System.Enum.TryParse<T>(Str(e, name), ignoreCase: true, out var v) && System.Enum.IsDefined(v) ? v : null;

    private sealed record ChatResponse([property: JsonPropertyName("choices")] List<Choice>? Choices);
    private sealed record Choice([property: JsonPropertyName("message")] Message? Message);
    private sealed record Message([property: JsonPropertyName("content")] string? Content);
}
