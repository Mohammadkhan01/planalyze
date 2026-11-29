using System.Globalization;
using System.Text.RegularExpressions;
using FarmOps.Application.Abstractions;
using FarmOps.Domain.Enums;

namespace FarmOps.Infrastructure.Ai;

/// <summary>
/// Offline, deterministic extractor for Bangla and English sentences. It is the default provider and the
/// fallback when the language model is unavailable, so the draft box always works.
/// </summary>
internal sealed partial class HeuristicExpenseExtractor : IExpenseExtractor
{
    private const string Left = @"(?<![\p{L}\p{M}\p{N}])";
    private const string Right = @"(?![\p{L}\p{M}\p{N}])";
    private const string BanglaSuffix = @"(?:ের|ে|কে|র)?";

    private static readonly (string Category, string[] Stems, string[] Exact)[] CategoryKeywords =
    [
        ("Feed", ["feed", "fodder", "খাবার", "খাদ্য", "ফিড", "দানা", "খৈল"], []),
        ("Medicine", ["medicine", "vaccin", "antibiotic", "vet ", "ওষুধ", "ঔষধ", "টিকা", "ভ্যাকসিন", "চিকিৎসা"], []),
        ("Seed", ["seed", "fingerling", "chick", "fry ", "বীজ", "পোনা", "চারা", "বাচ্চা"], []),
        ("Fertilizer", ["fertili", "urea", "ইউরিয়া", "পটাশ"], ["lime", "চুন", "সার"]),
        ("Labor", ["labor", "labour", "wage", "salary", "worker", "মজুরি", "বেতন", "শ্রমিক", "দিনমজুর"], []),
        ("Electricity", ["electric", "power bill", "বিদ্যুৎ", "বিদ্যুত", "কারেন্ট"], []),
        ("Fuel", ["fuel", "diesel", "petrol", "octane", "ডিজেল", "পেট্রল", "জ্বালানি", "অকটেন"], ["তেল"]),
        ("Water", ["irrigation", "সেচ", "পানি"], ["water"]),
        ("Repair", ["repair", "maintenance", "mend", "মেরামত", "রক্ষণাবেক্ষণ"], []),
        ("Transport", ["transport", "freight", "delivery", "পরিবহন", "গাড়ি ভাড়া", "ট্রাক ভাড়া", "ভ্যান ভাড়া"], []),
        ("Rent", ["lease", "লিজ"], ["rent", "ভাড়া"]),
        ("Equipment", ["equipment", "water pump", "tractor", "machine", "ট্রাক্টর", "যন্ত্র", "মেশিন"], ["pump", "motor", "পাম্প", "মোটর"]),
        ("Packaging", ["packag", "packet", "প্যাকেট", "বস্তা"], ["sack"])
    ];

    private static readonly (EnterpriseType Type, string[] Words)[] EnterpriseWords =
    [
        (EnterpriseType.Fish, ["fish", "pond", "মাছ", "পুকুর"]),
        (EnterpriseType.Poultry, ["poultry", "chicken", "broiler", "layer", "hen", "duck", "মুরগি", "মুরগী", "হাঁস"]),
        (EnterpriseType.Cattle, ["cattle", "cow", "dairy", "গরু", "গাভী"]),
        (EnterpriseType.Goat, ["goat", "ছাগল"]),
        (EnterpriseType.Vegetable, ["vegetable", "crop", "tomato", "সবজি", "সবজী", "ফসল", "টমেটো"])
    ];

    private static readonly string[] Months =
        ["january", "february", "march", "april", "may", "june", "july", "august", "september", "october", "november", "december"];

    private static readonly string[][] BanglaMonths =
    [
        ["জানুয়ারি", "জানুয়ারী"], ["ফেব্রুয়ারি", "ফেব্রুয়ারী"], ["মার্চ"], ["এপ্রিল"], ["মে"], ["জুন"],
        ["জুলাই"], ["আগস্ট"], ["সেপ্টেম্বর"], ["অক্টোবর"], ["নভেম্বর"], ["ডিসেম্বর"]
    ];

    public string Name => "heuristic";

    public Task<RawExpenseDraft> ExtractAsync(string text, ExpenseExtractionContext context, CancellationToken ct)
    {
        var normalized = Normalize(text);
        var confidence = new Dictionary<string, double>();

        var (unit, cycle, remaining) = MatchTargets(normalized, context);
        var amount = ExtractAmount(remaining, confidence);
        var category = DetectCategory(remaining, confidence);
        var (scope, enterprise) = DetectScope(remaining, unit, cycle, confidence);
        var (date, coverageStart, coverageEnd) = DetectDates(remaining, context.Today, confidence);

        var nature = ExpenseNature.Operating;
        if (category == "Equipment" && PurchaseVerb().IsMatch(remaining))
        {
            nature = ExpenseNature.Capital;
            confidence["nature"] = 0.5;
        }

        var draft = new RawExpenseDraft(
            amount, category, scope, enterprise, cycle?.FarmId ?? unit?.FarmId, unit?.Id, cycle?.Id,
            date, coverageStart, coverageEnd, nature, ExtractVendor(text), Truncate(text.Trim(), 200), confidence, Name);

        return Task.FromResult(draft);
    }

    internal static string Normalize(string input)
    {
        var chars = input.ToLowerInvariant().Select(c => c is >= '\u09E6' and <= '\u09EF' ? (char)('0' + (c - '\u09E6')) : c).ToArray();
        return WhitespaceRun().Replace(new string(chars), " ").Trim();
    }

    private static (ContextUnit? Unit, ContextCycle? Cycle, string Remaining) MatchTargets(string text, ExpenseExtractionContext ctx)
    {
        var remaining = text;

        ContextCycle? bestCycle = null;
        var bestCycleLength = 0;
        foreach (var c in ctx.ActiveCycles)
        {
            var name = Normalize(c.Name);
            if (name.Length > bestCycleLength && FindName(text, name) is not null)
            {
                bestCycle = c;
                bestCycleLength = name.Length;
            }
        }

        ContextUnit? bestUnit = null;
        var bestUnitLength = 0;
        foreach (var u in ctx.Units)
        {
            var name = Normalize(u.Name);
            if (name.Length > bestUnitLength && FindName(text, name) is not null)
            {
                bestUnit = u;
                bestUnitLength = name.Length;
            }
        }

        foreach (var name in new[] { bestCycle is null ? null : Normalize(bestCycle.Name), bestUnit is null ? null : Normalize(bestUnit.Name) })
        {
            if (name is not null && FindName(remaining, name) is { } m)
                remaining = remaining.Remove(m.Index, m.Length).Insert(m.Index, " ");
        }

        return (bestUnit, bestCycle, remaining);
    }

    private static Match? FindName(string text, string name)
    {
        var m = Regex.Match(text, Left + Regex.Escape(name) + @"(?![\p{N}])");
        return m.Success ? m : null;
    }

    private static decimal? ExtractAmount(string text, Dictionary<string, double> confidence)
    {
        const string number = @"(\d[\d,]*(?:\.\d+)?)";
        var marked = Regex.Match(text, @"(?:৳|\btk\.?|\btaka\b|\bbdt\b)\s*" + number)
                     is { Success: true } before
            ? before
            : Regex.Match(text, number + @"\s*(?:৳|\btk\b|\btaka\b|\bbdt\b|টাকা|/-)");

        if (marked.Success && TryParse(marked.Groups[1].Value, out var value))
        {
            confidence["amount"] = 0.9;
            return value;
        }

        var candidates = Regex.Matches(text, number)
            .Select(m => TryParse(m.Groups[1].Value, out var v) ? v : (decimal?)null)
            .Where(v => v is > 0)
            .Select(v => v!.Value)
            .ToList();

        var withoutYears = candidates.Where(v => !(v is >= 1900 and <= 2100 && v == decimal.Truncate(v))).ToList();
        var pool = withoutYears.Count > 0 ? withoutYears : candidates;
        if (pool.Count == 0) return null;

        confidence["amount"] = 0.5;
        return pool.Max();
    }

    private static bool TryParse(string raw, out decimal value) =>
        decimal.TryParse(raw.Replace(",", ""), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);

    private static string DetectCategory(string text, Dictionary<string, double> confidence)
    {
        string? best = null;
        var bestLength = 0;

        foreach (var (category, stems, exact) in CategoryKeywords)
        {
            foreach (var stem in stems)
            {
                var trimmed = stem.TrimEnd();
                if (trimmed.Length > bestLength && Regex.IsMatch(text, Left + Regex.Escape(trimmed)))
                {
                    best = category;
                    bestLength = trimmed.Length;
                }
            }

            foreach (var word in exact)
            {
                if (word.Length > bestLength && Regex.IsMatch(text, Left + Regex.Escape(word) + BanglaSuffix + Right))
                {
                    best = category;
                    bestLength = word.Length;
                }
            }
        }

        confidence["category"] = best is null ? 0.2 : 0.8;
        return best ?? "Other";
    }

    private static (ExpenseScope Scope, EnterpriseType? Enterprise) DetectScope(
        string text, ContextUnit? unit, ContextCycle? cycle, Dictionary<string, double> confidence)
    {
        if (cycle is not null)
        {
            confidence["scope"] = 0.9;
            return (ExpenseScope.Cycle, null);
        }

        if (unit is not null)
        {
            confidence["scope"] = 0.9;
            return (ExpenseScope.Unit, null);
        }

        foreach (var (type, words) in EnterpriseWords)
        {
            if (words.Any(w => Regex.IsMatch(text, Left + Regex.Escape(w))))
            {
                confidence["scope"] = 0.6;
                return (ExpenseScope.Enterprise, type);
            }
        }

        confidence["scope"] = 0.4;
        return (ExpenseScope.Farm, null);
    }

    private static (DateOnly? Date, DateOnly? Start, DateOnly? End) DetectDates(
        string text, DateOnly today, Dictionary<string, double> confidence)
    {
        if (Regex.IsMatch(text, Left + "(?:yesterday|গতকাল)" + Right))
        {
            confidence["date"] = 0.9;
            return (today.AddDays(-1), null, null);
        }

        if (Regex.IsMatch(text, Left + @"(?:last month|গত মাস)"))
        {
            var first = new DateOnly(today.Year, today.Month, 1).AddMonths(-1);
            return PeriodFor(first, today, confidence);
        }

        for (var i = 0; i < 12; i++)
        {
            var english = i == 4 ? Left + "may" + Right : Left + Months[i];
            var bangla = string.Join("|", BanglaMonths[i].Select(Regex.Escape));
            var banglaPattern = i == 4 ? Left + "মে" + @"(?![\p{L}\p{M}])" : Left + "(?:" + bangla + ")";

            if (Regex.IsMatch(text, english) || Regex.IsMatch(text, banglaPattern))
            {
                var year = i + 1 > today.Month ? today.Year - 1 : today.Year;
                var yearMatch = Regex.Match(text, @"\b(20\d{2})\b");
                if (yearMatch.Success) year = int.Parse(yearMatch.Groups[1].Value, CultureInfo.InvariantCulture);
                return PeriodFor(new DateOnly(year, i + 1, 1), today, confidence);
            }
        }

        if (Regex.IsMatch(text, Left + "(?:today|আজ)" + Right)) confidence["date"] = 0.9;
        else confidence["date"] = 0.5;
        return (null, null, null);
    }

    private static (DateOnly? Date, DateOnly? Start, DateOnly? End) PeriodFor(DateOnly firstOfMonth, DateOnly today, Dictionary<string, double> confidence)
    {
        var last = firstOfMonth.AddMonths(1).AddDays(-1);
        confidence["date"] = 0.8;
        confidence["period"] = 0.8;
        return (last < today ? last : today, firstOfMonth, last);
    }

    private static string? ExtractVendor(string text)
    {
        var english = EnglishVendor().Match(text);
        if (english.Success) return english.Groups[1].Value.Trim();

        var bangla = BanglaVendor().Match(text);
        return bangla.Success ? bangla.Groups[1].Value.Trim() : null;
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRun();

    [GeneratedRegex(@"(?<![\p{L}\p{M}])(?:bought|purchase|purchased|buy|কিনলাম|কিনেছি|ক্রয়)")]
    private static partial Regex PurchaseVerb();

    [GeneratedRegex(@"\bfrom\s+([A-Z][A-Za-z.&'-]*(?:\s+[A-Z][A-Za-z.&'-]*){0,3})")]
    private static partial Regex EnglishVendor();

    [GeneratedRegex(@"([\p{L}\p{M}]+(?:\s+[\p{L}\p{M}]+)?)\s+থেকে")]
    private static partial Regex BanglaVendor();
}
