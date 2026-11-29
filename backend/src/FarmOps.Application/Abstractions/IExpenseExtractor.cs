using FarmOps.Domain.Enums;

namespace FarmOps.Application.Abstractions;

public sealed record ContextFarm(Guid Id, string Name);
public sealed record ContextUnit(Guid Id, Guid FarmId, string Name, UnitType Type);
public sealed record ContextCycle(Guid Id, Guid FarmId, Guid UnitId, string Name, EnterpriseType Enterprise);

/// <summary>Only names and ids from the caller's own tenant. Never contains phone numbers, amounts or other tenants' data.</summary>
public sealed record ExpenseExtractionContext(
    DateOnly Today,
    IReadOnlyList<ContextFarm> Farms,
    IReadOnlyList<ContextUnit> Units,
    IReadOnlyList<ContextCycle> ActiveCycles,
    IReadOnlyList<string> Categories);

/// <summary>Untrusted output of an extractor. Always passed through <c>ExpenseDraftValidator</c> before use.</summary>
public sealed record RawExpenseDraft(
    decimal? Amount,
    string? Category,
    ExpenseScope? Scope,
    EnterpriseType? Enterprise,
    Guid? FarmId,
    Guid? UnitId,
    Guid? CycleId,
    DateOnly? Date,
    DateOnly? CoverageStart,
    DateOnly? CoverageEnd,
    ExpenseNature? Nature,
    string? Vendor,
    string? Note,
    IReadOnlyDictionary<string, double>? Confidence,
    string Provider);

/// <summary>Strategy: turns one sentence (Bangla, English or mixed) into a raw expense draft.</summary>
public interface IExpenseExtractor
{
    string Name { get; }
    Task<RawExpenseDraft> ExtractAsync(string text, ExpenseExtractionContext context, CancellationToken ct);
}
