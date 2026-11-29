using FarmOps.Domain.Enums;

namespace FarmOps.Domain.Allocation;

/// <summary>Splits one day's share of a cost between the cycles eligible to carry it.</summary>
public interface IAllocationStrategy
{
    AllocationMethod Method { get; }

    /// <param name="cycles">Eligible cycles, already in a deterministic order.</param>
    long[] Split(long amountMinor, IReadOnlyList<CycleSlice> cycles);
}

/// <summary>Template: subclasses only say how much a cycle weighs. Falls back to equal shares if any weight is missing.</summary>
public abstract class WeightedAllocationStrategy : IAllocationStrategy
{
    public abstract AllocationMethod Method { get; }

    protected abstract decimal? Weight(CycleSlice cycle);

    public long[] Split(long amountMinor, IReadOnlyList<CycleSlice> cycles)
    {
        var weights = cycles.Select(Weight).ToList();
        var usable = weights.All(w => w is > 0);
        var effective = usable ? weights.Select(w => w!.Value).ToList() : cycles.Select(_ => 1m).ToList();
        return LargestRemainder.Distribute(amountMinor, effective, cycles.Select(c => c.CycleId).ToList());
    }
}

public sealed class EqualAllocationStrategy : WeightedAllocationStrategy
{
    public override AllocationMethod Method => AllocationMethod.Equal;
    protected override decimal? Weight(CycleSlice cycle) => 1m;
}

public sealed class HeadCountAllocationStrategy : WeightedAllocationStrategy
{
    public override AllocationMethod Method => AllocationMethod.HeadCount;
    protected override decimal? Weight(CycleSlice cycle) => cycle.HeadCount;
}

public sealed class AreaAllocationStrategy : WeightedAllocationStrategy
{
    public override AllocationMethod Method => AllocationMethod.Area;
    protected override decimal? Weight(CycleSlice cycle) => cycle.Area;
}
