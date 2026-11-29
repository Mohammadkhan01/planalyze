namespace FarmOps.Application.Features.Reports;

public sealed record OutlookInput(
    DateOnly Today, DateOnly StartDate, DateOnly? ExpectedEndDate, decimal? ExpectedRevenue,
    decimal CostToDate, decimal RevenueToDate, decimal AvgDailyCost);

public sealed record OutlookResult(
    int? DaysRemaining, bool PastExpectedEnd,
    decimal? ProjectedCost, decimal? ProjectedRevenue, decimal? ProjectedProfit, decimal? ProjectedMarginPercent,
    OutlookStatus Status);

/// <summary>
/// A deliberately simple, explainable projection: what has been spent so far, plus the recent daily running cost for
/// the days still to go, against the revenue the owner expects. It needs an expected end date and expected revenue;
/// without both it says so instead of guessing.
/// </summary>
public static class CycleOutlook
{
    public const decimal OnTrackMarginPercent = 15m;

    public static OutlookResult Calculate(OutlookInput i)
    {
        int? remaining = i.ExpectedEndDate is { } end ? Math.Max(0, end.DayNumber - i.Today.DayNumber) : null;
        var past = i.ExpectedEndDate is { } e && e < i.Today;

        if (remaining is null || i.ExpectedRevenue is null)
            return new OutlookResult(remaining, past, null, null, null, null, OutlookStatus.NoForecast);

        var projectedCost = decimal.Round(i.CostToDate + i.AvgDailyCost * remaining.Value, 2);
        var projectedRevenue = Math.Max(i.ExpectedRevenue.Value, i.RevenueToDate);
        var profit = projectedRevenue - projectedCost;
        decimal? margin = projectedRevenue > 0 ? decimal.Round(profit / projectedRevenue * 100m, 1) : null;

        var status = profit < 0 ? OutlookStatus.AtRisk
            : margin is { } m && m >= OnTrackMarginPercent ? OutlookStatus.OnTrack
            : OutlookStatus.Tight;

        return new OutlookResult(remaining, past, projectedCost, projectedRevenue, profit, margin, status);
    }
}
