using Microsoft.EntityFrameworkCore;
using FarmOps.Application.Abstractions;
using FarmOps.Application.Common;
using FarmOps.Domain.Allocation;
using FarmOps.Domain.Common;
using FarmOps.Domain.Enums;

namespace FarmOps.Application.Features.Reports;

public interface IReportService
{
    Task<Result<CyclePnlDto>> CyclePnlAsync(Guid cycleId, DateOnly? from, DateOnly? to, CancellationToken ct);
    Task<Result<FarmPnlDto>> FarmPnlAsync(Guid farmId, DateOnly? from, DateOnly? to, CancellationToken ct);
    Task<Result<DailyOperationsDto>> DailyOperationsAsync(Guid farmId, DateOnly? date, CancellationToken ct);
}

/// <summary>
/// Builds profit and loss on demand from the allocation engine, so figures can never drift from the expense register.
/// Only operating expenses are charged; capital and non-farm spending is reported separately.
/// </summary>
public sealed class ReportService(IAppDbContext db, IClock clock) : IReportService
{
    private const int MaxWindowDays = 1096;
    private const string StockingCategory = "Seed";
    private static readonly AllocationEngine Engine = new();

    public async Task<Result<CyclePnlDto>> CyclePnlAsync(Guid cycleId, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        var cycle = await db.Cycles.AsNoTracking().FirstOrDefaultAsync(c => c.Id == cycleId, ct);
        if (cycle is null) return Errors.NotFound("Cycle not found.");

        var start = from ?? cycle.StartDate;
        var end = to ?? cycle.EndDate ?? clock.Today;
        if (Validate(start, end) is { } error) return error;

        var ledger = await BuildLedgerAsync(cycle.FarmId, start, end, ct);
        var mine = ledger.Lines.Where(l => l.CycleId == cycleId).ToList();

        var direct = mine.Where(l => ledger.Expenses[l.ExpenseId].Scope == ExpenseScope.Cycle).Sum(l => l.AmountMinor);
        var total = mine.Sum(l => l.AmountMinor);
        var revenue = await db.Sales.AsNoTracking()
            .Where(s => s.CycleId == cycleId && s.SaleDate >= start && s.SaleDate <= end)
            .SumAsync(s => (decimal?)s.Amount, ct) ?? 0m;

        var profit = revenue - Money.FromMinor(total);
        decimal? margin = revenue > 0 ? decimal.Round(profit / revenue * 100m, 1) : null;
        decimal? perHead = cycle.HeadCount is > 0 ? decimal.Round(Money.FromMinor(total) / cycle.HeadCount.Value, 2) : null;

        return Result<CyclePnlDto>.Success(new CyclePnlDto(
            cycle.Id, cycle.Name, cycle.Enterprise, start, end, revenue,
            Money.FromMinor(direct), Money.FromMinor(total - direct), Money.FromMinor(total), profit,
            margin, perHead, Breakdown(mine, ledger)));
    }

    public async Task<Result<FarmPnlDto>> FarmPnlAsync(Guid farmId, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        if (!await db.Farms.AnyAsync(f => f.Id == farmId, ct)) return Errors.NotFound("Farm not found.");

        var today = clock.Today;
        var start = from ?? new DateOnly(today.Year, today.Month, 1);
        var end = to ?? today;
        if (Validate(start, end) is { } error) return error;

        var ledger = await BuildLedgerAsync(farmId, start, end, ct);

        var cycleIds = ledger.Cycles.Keys.ToList();
        var revenueByCycle = await db.Sales.AsNoTracking()
            .Where(s => cycleIds.Contains(s.CycleId) && s.SaleDate >= start && s.SaleDate <= end)
            .GroupBy(s => s.CycleId)
            .Select(g => new { CycleId = g.Key, Amount = g.Sum(s => s.Amount) })
            .ToDictionaryAsync(x => x.CycleId, x => x.Amount, ct);

        var costByCycle = ledger.Lines.Where(l => l.CycleId != null)
            .GroupBy(l => l.CycleId!.Value).ToDictionary(g => g.Key, g => Money.FromMinor(g.Sum(l => l.AmountMinor)));

        var rows = ledger.Cycles.Values
            .Select(c =>
            {
                var revenue = revenueByCycle.GetValueOrDefault(c.Id);
                var cost = costByCycle.GetValueOrDefault(c.Id);
                return new FarmPnlCycleRow(c.Id, c.Name, c.Enterprise, c.Status, revenue, cost, revenue - cost);
            })
            .Where(r => r.Revenue != 0 || r.Cost != 0)
            .OrderByDescending(r => r.Profit).ThenBy(r => r.Name)
            .ToList();

        var idle = Money.FromMinor(ledger.Lines.Where(l => l.CycleId is null).Sum(l => l.AmountMinor));
        var cycleCost = rows.Sum(r => r.Cost);
        var revenueTotal = rows.Sum(r => r.Revenue);

        var excluded = await db.Expenses.AsNoTracking()
            .Where(e => e.FarmId == farmId && e.Nature != ExpenseNature.Operating && e.ExpenseDate >= start && e.ExpenseDate <= end)
            .SumAsync(e => (decimal?)e.Amount, ct) ?? 0m;

        return Result<FarmPnlDto>.Success(new FarmPnlDto(
            farmId, start, end, revenueTotal, cycleCost, idle, revenueTotal - cycleCost - idle, excluded, rows,
            Breakdown(ledger.Lines, ledger)));
    }

    public async Task<Result<DailyOperationsDto>> DailyOperationsAsync(Guid farmId, DateOnly? date, CancellationToken ct)
    {
        if (!await db.Farms.AnyAsync(f => f.Id == farmId, ct)) return Errors.NotFound("Farm not found.");

        var today = clock.Today;
        var day = date ?? today;
        if (day > today) return Errors.Validation("The date cannot be in the future.");

        const int chartDays = 14;
        const int rateWindow = 30;
        var cycles = await db.Cycles.AsNoTracking().Where(c => c.FarmId == farmId).ToListAsync(ct);
        var units = await db.Units.AsNoTracking().Where(u => u.FarmId == farmId).ToDictionaryAsync(u => u.Id, ct);
        var running = cycles.Where(c => c.IsActiveOn(day)).ToList();

        var floor = day.AddDays(-(MaxWindowDays - 1));
        var from = running.Count == 0 ? day.AddDays(-(rateWindow - 1)) : running.Min(c => c.StartDate);
        from = from < floor ? floor : from;
        var firstDay = day.AddDays(-(chartDays - 1));
        var rateStart = day.AddDays(-(rateWindow - 1));
        if (rateStart < from) from = rateStart;

        var slices = cycles.Select(c => Slices.From(c) with { Area = units.GetValueOrDefault(c.UnitId)?.Area }).ToList();
        var expenses = await db.Expenses.AsNoTracking()
            .Where(e => e.FarmId == farmId && e.Nature == ExpenseNature.Operating && e.CoverageEnd >= from && e.CoverageStart <= day)
            .ToListAsync(ct);
        var allocatable = expenses.Select(Slices.ToAllocatable).ToList();
        // Stocking (seed, chicks, fingerlings) happens once at the start, so it is left out of the running-cost rate
        // used for the projection. It still counts in what has been spent so far.
        var rateAllocatable = expenses.Where(e => e.Category != StockingCategory).Select(Slices.ToAllocatable).ToList();

        var toDate = Engine.Allocate(allocatable, slices, from, day);
        var costToDate = toDate.Where(l => l.CycleId != null)
            .GroupBy(l => l.CycleId!.Value).ToDictionary(g => g.Key, g => g.Sum(l => l.AmountMinor));

        var perDay = new List<(DateOnly Date, long Total, long Idle, Dictionary<Guid, long> ByCycle, Dictionary<Guid, long> Rate)>();
        for (var i = rateWindow - 1; i >= 0; i--)
        {
            var d = day.AddDays(-i);
            var lines = Engine.Allocate(allocatable, slices, d, d);
            var rateLines = Engine.Allocate(rateAllocatable, slices, d, d);
            perDay.Add((d, lines.Sum(l => l.AmountMinor), lines.Where(l => l.CycleId is null).Sum(l => l.AmountMinor),
                lines.Where(l => l.CycleId != null).GroupBy(l => l.CycleId!.Value).ToDictionary(g => g.Key, g => g.Sum(l => l.AmountMinor)),
                rateLines.Where(l => l.CycleId != null).GroupBy(l => l.CycleId!.Value).ToDictionary(g => g.Key, g => g.Sum(l => l.AmountMinor))));
        }

        var cycleIds = cycles.Select(c => c.Id).ToList();
        var salesByCycle = await db.Sales.AsNoTracking()
            .Where(s => s.SaleDate <= day && cycleIds.Contains(s.CycleId))
            .GroupBy(s => s.CycleId).Select(g => new { g.Key, Amount = g.Sum(s => s.Amount) })
            .ToDictionaryAsync(x => x.Key, x => x.Amount, ct);

        var salesWindow = await db.Sales.AsNoTracking()
            .Where(s => s.SaleDate >= firstDay && s.SaleDate <= day && cycleIds.Contains(s.CycleId))
            .Select(s => new { s.SaleDate, s.Amount }).ToListAsync(ct);
        var revenueByDay = salesWindow.GroupBy(s => s.SaleDate).ToDictionary(g => g.Key, g => g.Sum(s => s.Amount));

        var rows = running.Select(c =>
        {
            var daysRunning = day.DayNumber - c.StartDate.DayNumber + 1;
            var span = Math.Clamp(daysRunning, 1, rateWindow);
            var recent = perDay.TakeLast(span).ToList();
            var avg = Money.FromMinor(recent.Sum(p => p.Rate.GetValueOrDefault(c.Id))) / span;

            decimal? trend = null;
            if (daysRunning >= chartDays)
            {
                var lastTwo = perDay.TakeLast(chartDays).ToList();
                var last7 = lastTwo.TakeLast(7).Sum(p => p.Rate.GetValueOrDefault(c.Id));
                var prior7 = lastTwo.Take(7).Sum(p => p.Rate.GetValueOrDefault(c.Id));
                if (prior7 > 0) trend = decimal.Round((decimal)(last7 - prior7) / prior7 * 100m, 1);
            }

            var cost = Money.FromMinor(costToDate.GetValueOrDefault(c.Id));
            var revenue = salesByCycle.GetValueOrDefault(c.Id);
            var outlook = CycleOutlook.Calculate(new OutlookInput(day, c.StartDate, c.ExpectedEndDate, c.ExpectedRevenue, cost, revenue, avg));

            return new CycleOutlookDto(
                c.Id, c.Name, c.Enterprise, units.GetValueOrDefault(c.UnitId)?.Name ?? string.Empty, c.StartDate, daysRunning,
                c.ExpectedEndDate, outlook.DaysRemaining, outlook.PastExpectedEnd, c.ExpectedRevenue,
                Money.FromMinor(perDay[^1].ByCycle.GetValueOrDefault(c.Id)), decimal.Round(avg, 2), trend,
                cost, revenue, revenue - cost,
                outlook.ProjectedCost, outlook.ProjectedRevenue, outlook.ProjectedProfit, outlook.ProjectedMarginPercent, outlook.Status);
        }).OrderBy(r => r.Enterprise).ThenBy(r => r.Name).ToList();

        var monthStart = new DateOnly(day.Year, day.Month, 1);
        var month = await FarmPnlAsync(farmId, monthStart, day, ct);
        var monthPnl = month.Value!;

        var forecast = rows.Where(r => r.ProjectedProfit is not null).ToList();
        var paidToday = await db.Expenses.AsNoTracking()
            .Where(e => e.FarmId == farmId && e.Nature == ExpenseNature.Operating && e.ExpenseDate == day)
            .SumAsync(e => (decimal?)e.Amount, ct) ?? 0m;

        var points = perDay.TakeLast(chartDays).Select(p => new DailyPointDto(p.Date, Money.FromMinor(p.Total), revenueByDay.GetValueOrDefault(p.Date))).ToList();
        return Result<DailyOperationsDto>.Success(new DailyOperationsDto(
            farmId, day, points[^1].Cost, Money.FromMinor(perDay[^1].Idle), paidToday, points[^1].Revenue,
            decimal.Round(points.Average(p => p.Cost), 2),
            monthPnl.CycleCost + monthPnl.IdleOverhead, monthPnl.Revenue, monthPnl.Profit,
            forecast.Count == 0 ? null : forecast.Sum(r => r.ProjectedProfit!.Value), forecast.Count, points, rows));
    }

    private Error? Validate(DateOnly from, DateOnly to)
    {
        if (to < from) return Errors.Validation("'to' cannot be before 'from'.");
        if (to.DayNumber - from.DayNumber + 1 > MaxWindowDays) return Errors.Validation($"The window can span at most {MaxWindowDays} days.");
        return null;
    }

    private async Task<Ledger> BuildLedgerAsync(Guid farmId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var cycles = await db.Cycles.AsNoTracking().Where(c => c.FarmId == farmId).ToListAsync(ct);
        var areas = await db.Units.AsNoTracking().Where(u => u.FarmId == farmId).ToDictionaryAsync(u => u.Id, u => u.Area, ct);
        var slices = cycles.Select(c => Slices.From(c) with { Area = areas.GetValueOrDefault(c.UnitId) }).ToList();

        var expenses = await db.Expenses.AsNoTracking()
            .Where(e => e.FarmId == farmId && e.Nature == ExpenseNature.Operating && e.CoverageEnd >= from && e.CoverageStart <= to)
            .ToListAsync(ct);

        var lines = Engine.Allocate(expenses.Select(Slices.ToAllocatable), slices, from, to);
        return new Ledger(lines, expenses.ToDictionary(e => e.Id), cycles.ToDictionary(c => c.Id));
    }

    private static List<CostBreakdownDto> Breakdown(IEnumerable<AllocationLine> lines, Ledger ledger) =>
        lines.GroupBy(l => ledger.Expenses[l.ExpenseId].Category)
            .Select(g => new CostBreakdownDto(g.Key, Money.FromMinor(g.Sum(l => l.AmountMinor))))
            .Where(b => b.Amount != 0)
            .OrderByDescending(b => b.Amount)
            .ToList();

    private sealed record Ledger(
        IReadOnlyList<AllocationLine> Lines,
        Dictionary<Guid, FarmOps.Domain.Entities.Expense> Expenses,
        Dictionary<Guid, FarmOps.Domain.Entities.ProductionCycle> Cycles);
}
