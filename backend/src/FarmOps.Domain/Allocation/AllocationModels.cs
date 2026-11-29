using FarmOps.Domain.Enums;

namespace FarmOps.Domain.Allocation;

/// <summary>The facts about a cycle that the allocation engine needs. Keeps the engine independent of EF entities.</summary>
public sealed record CycleSlice(
    Guid CycleId, Guid FarmId, Guid UnitId, EnterpriseType Enterprise,
    DateOnly Start, DateOnly? End, decimal? HeadCount, decimal? Area)
{
    public bool IsActiveOn(DateOnly day) => day >= Start && (End is null || day <= End);
}

public sealed record ExpenseToAllocate(
    Guid ExpenseId, Guid FarmId, ExpenseScope Scope, EnterpriseType? Enterprise, Guid? UnitId, Guid? CycleId,
    DateOnly CoverageStart, DateOnly CoverageEnd, long AmountMinor, AllocationMethod Method);

/// <param name="CycleId">Null means idle overhead: no cycle was active to carry the cost on those days.</param>
public sealed record AllocationLine(Guid ExpenseId, Guid? CycleId, long AmountMinor, int Days);
