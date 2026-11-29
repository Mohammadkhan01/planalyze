using FarmOps.Domain.Enums;

namespace FarmOps.Domain.Allocation;

/// <summary>
/// Spreads each expense per day across the cycles that can carry it on that day.
/// Every expense is fully accounted for: allocated lines plus idle overhead always equal the expense amount
/// (for the days inside the requested window).
/// </summary>
public sealed class AllocationEngine
{
    private readonly IReadOnlyDictionary<AllocationMethod, IAllocationStrategy> _strategies;

    public AllocationEngine() : this([new EqualAllocationStrategy(), new HeadCountAllocationStrategy(), new AreaAllocationStrategy()])
    {
    }

    public AllocationEngine(IEnumerable<IAllocationStrategy> strategies) =>
        _strategies = strategies.ToDictionary(s => s.Method);

    public IReadOnlyList<AllocationLine> Allocate(
        IEnumerable<ExpenseToAllocate> expenses,
        IReadOnlyList<CycleSlice> cycles,
        DateOnly? from = null,
        DateOnly? to = null)
    {
        var ordered = cycles.OrderBy(c => c.CycleId).ToList();
        var lines = new List<AllocationLine>();

        foreach (var expense in expenses.OrderBy(e => e.ExpenseId))
            lines.AddRange(AllocateOne(expense, ordered, from, to));

        return lines;
    }

    private IEnumerable<AllocationLine> AllocateOne(
        ExpenseToAllocate expense, IReadOnlyList<CycleSlice> cycles, DateOnly? from, DateOnly? to)
    {
        var strategy = _strategies[expense.Method];
        var sign = Math.Sign(expense.AmountMinor);
        var total = Math.Abs(expense.AmountMinor);
        var days = expense.CoverageEnd.DayNumber - expense.CoverageStart.DayNumber + 1;
        var baseShare = total / days;
        var extraDays = total % days;

        var perCycle = new Dictionary<Guid, (long Amount, int Days)>();
        long idle = 0;
        var idleDays = 0;

        for (var i = 0; i < days; i++)
        {
            var day = expense.CoverageStart.AddDays(i);
            if ((from is { } f && day < f) || (to is { } t && day > t)) continue;

            var dayAmount = baseShare + (i < extraDays ? 1 : 0);
            var eligible = Eligible(expense, cycles, day);

            if (eligible.Count == 0)
            {
                idle += dayAmount;
                idleDays++;
                continue;
            }

            var split = strategy.Split(dayAmount, eligible);
            for (var c = 0; c < eligible.Count; c++)
            {
                var current = perCycle.GetValueOrDefault(eligible[c].CycleId);
                perCycle[eligible[c].CycleId] = (current.Amount + split[c], current.Days + 1);
            }
        }

        foreach (var (cycleId, value) in perCycle)
            yield return new AllocationLine(expense.ExpenseId, cycleId, sign * value.Amount, value.Days);

        if (idleDays > 0)
            yield return new AllocationLine(expense.ExpenseId, null, sign * idle, idleDays);
    }

    private static List<CycleSlice> Eligible(ExpenseToAllocate e, IReadOnlyList<CycleSlice> cycles, DateOnly day) =>
        e.Scope switch
        {
            ExpenseScope.Cycle => cycles.Where(c => c.CycleId == e.CycleId).ToList(),
            ExpenseScope.Unit => cycles.Where(c => c.UnitId == e.UnitId && c.IsActiveOn(day)).ToList(),
            ExpenseScope.Enterprise => cycles.Where(c => c.FarmId == e.FarmId && c.Enterprise == e.Enterprise && c.IsActiveOn(day)).ToList(),
            _ => cycles.Where(c => c.FarmId == e.FarmId && c.IsActiveOn(day)).ToList()
        };
}
