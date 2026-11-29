using FarmOps.Domain.Enums;

namespace FarmOps.Application.Features.Reports;

public sealed record CostBreakdownDto(string Category, decimal Amount);

public sealed record CyclePnlDto(
    Guid CycleId, string Name, EnterpriseType Enterprise, DateOnly From, DateOnly To,
    decimal Revenue, decimal DirectCost, decimal AllocatedCost, decimal TotalCost, decimal Profit,
    decimal? MarginPercent, decimal? CostPerHead, IReadOnlyList<CostBreakdownDto> Breakdown);

public sealed record FarmPnlCycleRow(
    Guid CycleId, string Name, EnterpriseType Enterprise, CycleStatus Status,
    decimal Revenue, decimal Cost, decimal Profit);

public sealed record FarmPnlDto(
    Guid FarmId, DateOnly From, DateOnly To,
    decimal Revenue, decimal CycleCost, decimal IdleOverhead, decimal Profit,
    decimal ExcludedSpending, IReadOnlyList<FarmPnlCycleRow> Cycles, IReadOnlyList<CostBreakdownDto> CostByCategory);
