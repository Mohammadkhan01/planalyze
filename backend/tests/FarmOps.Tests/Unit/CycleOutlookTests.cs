using FarmOps.Application.Features.Reports;

namespace FarmOps.Tests.Unit;

public sealed class CycleOutlookTests
{
    private static readonly DateOnly Today = new(2026, 6, 10);

    private static OutlookResult Run(DateOnly? end, decimal? expectedRevenue, decimal cost = 1000, decimal revenue = 0, decimal avg = 100) =>
        CycleOutlook.Calculate(new OutlookInput(Today, Today.AddDays(-9), end, expectedRevenue, cost, revenue, avg));

    [Fact]
    public void Projects_cost_from_the_recent_daily_rate_for_the_days_left()
    {
        var r = Run(Today.AddDays(10), 5000);

        Assert.Equal(10, r.DaysRemaining);
        Assert.Equal(2000m, r.ProjectedCost);
        Assert.Equal(5000m, r.ProjectedRevenue);
        Assert.Equal(3000m, r.ProjectedProfit);
        Assert.Equal(60.0m, r.ProjectedMarginPercent);
        Assert.Equal(OutlookStatus.OnTrack, r.Status);
    }

    [Theory]
    [InlineData(1900, OutlookStatus.AtRisk)]
    [InlineData(2000, OutlookStatus.Tight)]
    [InlineData(2300, OutlookStatus.Tight)]
    [InlineData(2400, OutlookStatus.OnTrack)]
    public void Status_follows_the_projected_margin(double expectedRevenue, OutlookStatus expected)
    {
        // Projected cost is 2000, so these margins are -5.3%, 0%, 13.0% and 16.7%; on track starts at 15%.
        Assert.Equal(expected, Run(Today.AddDays(10), (decimal)expectedRevenue).Status);
    }

    [Fact]
    public void Revenue_already_earned_is_never_projected_below_what_was_sold()
    {
        var r = Run(Today.AddDays(5), 1000, revenue: 4000);
        Assert.Equal(4000m, r.ProjectedRevenue);
    }

    [Fact]
    public void Missing_forecast_inputs_give_no_projection_instead_of_a_guess()
    {
        Assert.Equal(OutlookStatus.NoForecast, Run(null, 5000).Status);
        Assert.Equal(OutlookStatus.NoForecast, Run(Today.AddDays(5), null).Status);
        Assert.Null(Run(null, null).ProjectedProfit);
    }

    [Fact]
    public void A_cycle_past_its_expected_end_stops_adding_projected_cost_and_is_flagged()
    {
        var r = Run(Today.AddDays(-3), 5000);

        Assert.True(r.PastExpectedEnd);
        Assert.Equal(0, r.DaysRemaining);
        Assert.Equal(1000m, r.ProjectedCost);
    }

    [Fact]
    public void Zero_expected_revenue_has_no_margin_and_is_a_loss_risk_when_there_is_cost()
    {
        var r = Run(Today.AddDays(5), 0);
        Assert.Null(r.ProjectedMarginPercent);
        Assert.Equal(OutlookStatus.AtRisk, r.Status);
    }
}
