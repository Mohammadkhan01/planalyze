using FarmOps.Application.Abstractions;
using FarmOps.Domain.Common;
using FarmOps.Domain.Enums;

namespace FarmOps.Application.Features.Ai;

/// <summary>
/// Model output is untrusted data. This turns it into a safe draft: ids must exist in the caller's own context,
/// scope must be consistent, amounts and dates must be plausible, and anything dubious becomes a warning.
/// </summary>
public static class ExpenseDraftValidator
{
    private const int MaxTextLength = 500;

    public static ExpenseDraftDto Validate(RawExpenseDraft raw, ExpenseExtractionContext ctx, decimal maxAmount)
    {
        var warnings = new List<string>();

        var amount = ValidateAmount(raw.Amount, maxAmount, warnings);
        var category = ValidateCategory(raw.Category, warnings);

        var cycle = raw.CycleId is { } cid ? ctx.ActiveCycles.FirstOrDefault(c => c.Id == cid) : null;
        if (raw.CycleId is not null && cycle is null) warnings.Add("The suggested cycle was not found and was ignored.");

        var unit = raw.UnitId is { } uid ? ctx.Units.FirstOrDefault(u => u.Id == uid) : null;
        if (raw.UnitId is not null && unit is null) warnings.Add("The suggested unit was not found and was ignored.");
        if (unit is null && cycle is not null) unit = ctx.Units.FirstOrDefault(u => u.Id == cycle.UnitId);

        var scope = ValidateScope(raw, cycle, unit, warnings, out var enterprise);

        var farmId = cycle?.FarmId ?? unit?.FarmId ?? ctx.Farms.FirstOrDefault(f => f.Id == raw.FarmId)?.Id;
        if (farmId is null && ctx.Farms.Count == 1) farmId = ctx.Farms[0].Id;
        if (farmId is null) warnings.Add("Choose the farm this expense belongs to.");

        var date = ValidateDate(raw.Date, ctx.Today, warnings);
        var (start, end) = ValidateCoverage(raw.CoverageStart, raw.CoverageEnd, date, warnings);

        var nature = raw.Nature ?? ExpenseNature.Operating;
        if (nature != ExpenseNature.Operating)
            warnings.Add($"Marked as {nature}: it will be recorded but not charged to any cycle's profit.");

        return new ExpenseDraftDto(
            amount, category, scope, enterprise,
            farmId, scope is ExpenseScope.Unit or ExpenseScope.Cycle ? unit?.Id : null,
            scope == ExpenseScope.Cycle ? cycle?.Id : null,
            date, start, end, nature,
            Clean(raw.Vendor, 120), Clean(raw.Note, MaxTextLength),
            ClampConfidence(raw.Confidence), warnings, raw.Provider);
    }

    private static decimal? ValidateAmount(decimal? amount, decimal max, List<string> warnings)
    {
        if (amount is null or <= 0)
        {
            warnings.Add("No amount could be read. Enter it manually.");
            return null;
        }

        var rounded = decimal.Round(amount.Value, Money.Scale, MidpointRounding.AwayFromZero);
        if (rounded > max) warnings.Add($"The amount is unusually large (above {max:N0}). Please double-check it.");
        return rounded;
    }

    private static string ValidateCategory(string? category, List<string> warnings)
    {
        if (!string.IsNullOrWhiteSpace(category) && ExpenseCategories.IsValid(category))
            return ExpenseCategories.Normalize(category);

        warnings.Add("The category was unclear and was set to Other.");
        return ExpenseCategories.Other;
    }

    private static ExpenseScope ValidateScope(
        RawExpenseDraft raw, ContextCycle? cycle, ContextUnit? unit, List<string> warnings, out EnterpriseType? enterprise)
    {
        enterprise = null;
        var requested = raw.Scope ?? ExpenseScope.Farm;

        switch (requested)
        {
            case ExpenseScope.Cycle when cycle is not null:
                return ExpenseScope.Cycle;
            case ExpenseScope.Unit when unit is not null:
                return ExpenseScope.Unit;
            case ExpenseScope.Enterprise when raw.Enterprise is { } e && Enum.IsDefined(e):
                enterprise = e;
                return ExpenseScope.Enterprise;
        }

        if (requested != ExpenseScope.Farm)
            warnings.Add("The target could not be confirmed, so the cost is set to the whole farm.");
        return ExpenseScope.Farm;
    }

    private static DateOnly ValidateDate(DateOnly? date, DateOnly today, List<string> warnings)
    {
        if (date is null) return today;

        if (date > today.AddDays(1))
        {
            warnings.Add("The date was in the future and was set to today.");
            return today;
        }

        if (date < today.AddYears(-5))
        {
            warnings.Add("The date was too far in the past and was set to today.");
            return today;
        }

        return date.Value;
    }

    private static (DateOnly Start, DateOnly End) ValidateCoverage(DateOnly? start, DateOnly? end, DateOnly date, List<string> warnings)
    {
        if (start is null && end is null) return (date, date);

        var s = start ?? end!.Value;
        var e = end ?? start!.Value;
        if (e < s || e.DayNumber - s.DayNumber > 730)
        {
            warnings.Add("The period was not valid, so the cost is dated to a single day.");
            return (date, date);
        }

        return (s, e);
    }

    private static string? Clean(string? value, int max)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed)) return null;
        return trimmed.Length <= max ? trimmed : trimmed[..max];
    }

    private static IReadOnlyDictionary<string, double> ClampConfidence(IReadOnlyDictionary<string, double>? confidence) =>
        confidence?.ToDictionary(kv => kv.Key, kv => Math.Clamp(double.IsNaN(kv.Value) ? 0 : kv.Value, 0, 1))
        ?? new Dictionary<string, double>();
}
