using FarmOps.Application.Features.Animals;

namespace FarmOps.Tests.Unit;

public sealed class FattenPlannerTests
{
    private static readonly DateOnly D0 = new(2026, 1, 1);

    [Fact]
    public void Daily_gain_needs_two_weighings_a_week_apart()
    {
        Assert.Null(FattenPlanner.DailyGain([]));
        Assert.Null(FattenPlanner.DailyGain([(D0, 100m)]));
        Assert.Null(FattenPlanner.DailyGain([(D0, 100m), (D0.AddDays(3), 102m)]));
        Assert.Equal(0.5m, FattenPlanner.DailyGain([(D0, 100m), (D0.AddDays(10), 105m)]));
    }

    [Fact]
    public void Daily_gain_ignores_the_order_the_weighings_were_entered_in()
    {
        Assert.Equal(0.5m, FattenPlanner.DailyGain([(D0.AddDays(10), 105m), (D0, 100m)]));
    }

    [Fact]
    public void Projection_adds_the_gain_for_every_day_until_the_target_and_never_loses_weight()
    {
        Assert.Equal(115m, FattenPlanner.ProjectedKg(100m, D0, D0.AddDays(30), 0.5m));
        Assert.Equal(100m, FattenPlanner.ProjectedKg(100m, D0, D0.AddDays(30), -0.4m));
        Assert.Equal(100m, FattenPlanner.ProjectedKg(100m, D0, D0.AddDays(-5), 0.5m));
    }

    [Fact]
    public void Days_to_weight_rounds_up_and_is_unknown_when_the_animal_is_not_gaining()
    {
        Assert.Equal(0, FattenPlanner.DaysToWeight(120m, 110m, 0m));
        Assert.Equal(20, FattenPlanner.DaysToWeight(100m, 110m, 0.5m));
        Assert.Equal(21, FattenPlanner.DaysToWeight(100m, 110m, 0.48m));
        Assert.Equal(7, FattenPlanner.DaysToWeight(100m, 103m, 0.45m));
        Assert.Null(FattenPlanner.DaysToWeight(100m, 110m, 0m));
        Assert.Null(FattenPlanner.DaysToWeight(100m, 110m, -1m));
    }
}
