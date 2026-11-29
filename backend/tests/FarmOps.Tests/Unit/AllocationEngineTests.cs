using FarmOps.Domain.Allocation;
using FarmOps.Domain.Enums;

namespace FarmOps.Tests.Unit;

public sealed class AllocationEngineTests
{
    private static readonly Guid Farm = Guid.Parse("00000000-0000-0000-0000-0000000000f1");
    private static readonly DateOnly June1 = new(2026, 6, 1);
    private static readonly DateOnly June30 = new(2026, 6, 30);
    private readonly AllocationEngine _engine = new();

    private static Guid Id(int n) => new($"00000000-0000-0000-0000-{n:D12}");

    private static CycleSlice Cycle(int n, DateOnly start, DateOnly? end = null, EnterpriseType type = EnterpriseType.Fish,
        decimal? head = null, decimal? area = null, int unit = 0) =>
        new(Id(n), Farm, Id(unit == 0 ? 100 + n : unit), type, start, end, head, area);

    private static ExpenseToAllocate Farmwide(int n, long minor, DateOnly from, DateOnly to, AllocationMethod method = AllocationMethod.Equal) =>
        new(Id(900 + n), Farm, ExpenseScope.Farm, null, null, null, from, to, minor, method);

    private static long Sum(IEnumerable<AllocationLine> lines, Guid? cycle) => lines.Where(l => l.CycleId == cycle).Sum(l => l.AmountMinor);

    [Fact]
    public void Hand_calculated_month_with_a_cycle_that_starts_mid_month()
    {
        // 3000.00 over 30 days = 100.00/day. Fish all month, broilers from 16 June.
        var lines = _engine.Allocate(
            [Farmwide(1, 300_000, June1, June30)],
            [Cycle(1, June1), Cycle(2, June1.AddDays(15), type: EnterpriseType.Poultry)]);

        Assert.Equal(225_000, Sum(lines, Id(1)));
        Assert.Equal(75_000, Sum(lines, Id(2)));
        Assert.Equal(0, Sum(lines, null));
        Assert.Equal(30, lines.Single(l => l.CycleId == Id(1)).Days);
        Assert.Equal(15, lines.Single(l => l.CycleId == Id(2)).Days);
    }

    [Fact]
    public void Head_count_strategy_shares_by_weight()
    {
        var lines = _engine.Allocate(
            [Farmwide(1, 10_000, June1, June1, AllocationMethod.HeadCount)],
            [Cycle(1, June1, head: 1000), Cycle(2, June1, head: 3000)]);

        Assert.Equal(2_500, Sum(lines, Id(1)));
        Assert.Equal(7_500, Sum(lines, Id(2)));
    }

    [Fact]
    public void Area_strategy_shares_by_area()
    {
        var lines = _engine.Allocate(
            [Farmwide(1, 9_000, June1, June1, AllocationMethod.Area)],
            [Cycle(1, June1, area: 10), Cycle(2, June1, area: 20)]);

        Assert.Equal(3_000, Sum(lines, Id(1)));
        Assert.Equal(6_000, Sum(lines, Id(2)));
    }

    [Fact]
    public void Weighted_strategy_falls_back_to_equal_when_a_weight_is_missing()
    {
        var lines = _engine.Allocate(
            [Farmwide(1, 10_000, June1, June1, AllocationMethod.HeadCount)],
            [Cycle(1, June1, head: 1000), Cycle(2, June1, head: null)]);

        Assert.Equal(5_000, Sum(lines, Id(1)));
        Assert.Equal(5_000, Sum(lines, Id(2)));
    }

    [Fact]
    public void Days_without_an_active_cycle_become_idle_overhead()
    {
        // 10 days, 100/day. The only cycle starts on day 6, so the first 5 days are idle.
        var lines = _engine.Allocate([Farmwide(1, 100_000, June1, June1.AddDays(9))], [Cycle(1, June1.AddDays(5))]);

        Assert.Equal(50_000, Sum(lines, null));
        Assert.Equal(50_000, Sum(lines, Id(1)));
    }

    [Fact]
    public void No_cycles_at_all_means_everything_is_idle()
    {
        var lines = _engine.Allocate([Farmwide(1, 12_345, June1, June30)], []);

        var idle = Assert.Single(lines);
        Assert.Null(idle.CycleId);
        Assert.Equal(12_345, idle.AmountMinor);
        Assert.Equal(30, idle.Days);
    }

    [Fact]
    public void Rounding_remainders_are_assigned_deterministically_and_nothing_is_lost()
    {
        var expense = Farmwide(1, 10_000, June1, June1.AddDays(2));
        var cycles = new[] { Cycle(1, June1), Cycle(2, June1), Cycle(3, June1) };

        var first = _engine.Allocate([expense], cycles);
        var second = _engine.Allocate([expense], cycles.Reverse().ToArray());

        Assert.Equal(10_000, first.Sum(l => l.AmountMinor));
        Assert.Equal(first.OrderBy(l => l.CycleId).Select(l => l.AmountMinor), second.OrderBy(l => l.CycleId).Select(l => l.AmountMinor));
    }

    [Fact]
    public void Window_only_counts_days_inside_it()
    {
        var lines = _engine.Allocate([Farmwide(1, 300_000, June1, June30)], [Cycle(1, June1)], June1, June1.AddDays(9));

        Assert.Equal(100_000, lines.Sum(l => l.AmountMinor));
    }

    [Fact]
    public void Cycle_scope_charges_that_cycle_even_outside_its_dates()
    {
        var expense = new ExpenseToAllocate(Id(901), Farm, ExpenseScope.Cycle, null, null, Id(1), June1, June1, 5_000, AllocationMethod.Equal);

        var lines = _engine.Allocate([expense], [Cycle(1, June1.AddDays(10)), Cycle(2, June1)]);

        var line = Assert.Single(lines);
        Assert.Equal(Id(1), line.CycleId);
        Assert.Equal(5_000, line.AmountMinor);
    }

    [Fact]
    public void Enterprise_and_unit_scopes_only_reach_matching_cycles()
    {
        var enterprise = new ExpenseToAllocate(Id(901), Farm, ExpenseScope.Enterprise, EnterpriseType.Poultry, null, null, June1, June1, 1_000, AllocationMethod.Equal);
        var unit = new ExpenseToAllocate(Id(902), Farm, ExpenseScope.Unit, null, Id(777), null, June1, June1, 600, AllocationMethod.Equal);
        var cycles = new[]
        {
            Cycle(1, June1, type: EnterpriseType.Fish),
            Cycle(2, June1, type: EnterpriseType.Poultry),
            Cycle(3, June1, type: EnterpriseType.Vegetable, unit: 777)
        };

        var lines = _engine.Allocate([enterprise, unit], cycles);

        Assert.Equal(1_000, lines.Single(l => l.ExpenseId == Id(901)).AmountMinor);
        Assert.Equal(Id(2), lines.Single(l => l.ExpenseId == Id(901)).CycleId);
        Assert.Equal(Id(3), lines.Single(l => l.ExpenseId == Id(902)).CycleId);
    }

    [Fact]
    public void Negative_adjustments_are_allocated_with_the_same_shape()
    {
        var lines = _engine.Allocate([Farmwide(1, -10_000, June1, June1, AllocationMethod.HeadCount)],
            [Cycle(1, June1, head: 1000), Cycle(2, June1, head: 3000)]);

        Assert.Equal(-2_500, Sum(lines, Id(1)));
        Assert.Equal(-7_500, Sum(lines, Id(2)));
    }

    [Fact]
    public void Property_every_expense_is_fully_accounted_for()
    {
        var random = new Random(20260611);
        for (var round = 0; round < 300; round++)
        {
            var cycles = Enumerable.Range(1, random.Next(0, 6))
                .Select(n => Cycle(n, June1.AddDays(random.Next(-10, 40)),
                    random.Next(3) == 0 ? June1.AddDays(random.Next(40, 90)) : null,
                    (EnterpriseType)random.Next(0, 5),
                    random.Next(3) == 0 ? null : random.Next(1, 5000),
                    random.Next(3) == 0 ? null : random.Next(1, 90) / 4m))
                .ToList();

            var expenses = Enumerable.Range(1, random.Next(1, 8)).Select(n =>
            {
                var from = June1.AddDays(random.Next(0, 30));
                var to = from.AddDays(random.Next(0, 45));
                var scope = (ExpenseScope)random.Next(0, 4);
                var minor = random.Next(1, 5_000_000) * (random.Next(8) == 0 ? -1 : 1);
                return new ExpenseToAllocate(
                    Id(900 + n), Farm, scope, (EnterpriseType)random.Next(0, 5),
                    cycles.Count > 0 ? cycles[random.Next(cycles.Count)].UnitId : null,
                    cycles.Count > 0 ? cycles[random.Next(cycles.Count)].CycleId : null,
                    from, to, minor, (AllocationMethod)random.Next(0, 3));
            }).ToList();

            var lines = _engine.Allocate(expenses, cycles);

            foreach (var e in expenses)
            {
                Assert.Equal(e.AmountMinor, lines.Where(l => l.ExpenseId == e.ExpenseId).Sum(l => l.AmountMinor));
                Assert.All(lines.Where(l => l.ExpenseId == e.ExpenseId), l => Assert.True(Math.Sign(l.AmountMinor) != -Math.Sign(e.AmountMinor)));
            }
        }
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(100, 3)]
    [InlineData(7, 4)]
    [InlineData(999_999_999, 7)]
    public void Largest_remainder_always_sums_to_the_total(long total, int parts)
    {
        var weights = Enumerable.Range(1, parts).Select(i => (decimal)i * 1.5m).ToList();
        var keys = Enumerable.Range(1, parts).Select(Id).ToList();

        var split = LargestRemainder.Distribute(total, weights, keys);

        Assert.Equal(total, split.Sum());
        Assert.All(split, p => Assert.True(p >= 0));
    }
}
