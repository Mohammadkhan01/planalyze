using FarmOps.Domain.Enums;

namespace FarmOps.Application.Features.Reports;

public enum OutlookStatus { NoForecast, OnTrack, Tight, AtRisk }

public sealed record DailyPointDto(DateOnly Date, decimal Cost, decimal Revenue);

/// <summary>How one running cycle is doing today, and where it is heading if it keeps going as it is.</summary>
public sealed record CycleOutlookDto(
    Guid CycleId, string Name, EnterpriseType Enterprise, string UnitName, DateOnly StartDate, int DaysRunning,
    DateOnly? ExpectedEndDate, int? DaysRemaining, bool PastExpectedEnd, decimal? ExpectedRevenue,
    decimal CostToday, decimal AvgDailyCost, decimal? CostTrendPercent,
    decimal CostToDate, decimal RevenueToDate, decimal ProfitToDate,
    decimal? ProjectedCost, decimal? ProjectedRevenue, decimal? ProjectedProfit, decimal? ProjectedMarginPercent,
    OutlookStatus Status);

public sealed record DailyOperationsDto(
    Guid FarmId, DateOnly Date,
    decimal CostToday, decimal IdleCostToday, decimal PaidToday, decimal RevenueToday, decimal AvgDailyCost,
    decimal MonthCost, decimal MonthRevenue, decimal MonthProfit,
    decimal? ProjectedProfit, int CyclesWithForecast,
    IReadOnlyList<DailyPointDto> Last14Days,
    IReadOnlyList<CycleOutlookDto> Cycles);
