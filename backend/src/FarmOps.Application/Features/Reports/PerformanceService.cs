using Microsoft.EntityFrameworkCore;
using FarmOps.Application.Abstractions;
using FarmOps.Application.Common;
using FarmOps.Domain.Common;
using FarmOps.Domain.Enums;

namespace FarmOps.Application.Features.Reports;

public sealed record BatchOutputDto(string Product, string Unit, decimal Quantity, decimal Revenue, bool IsMain, decimal? CostPerUnit);

/// <summary>
/// How one batch did: the head count and deaths, what it cost, how much feed went in, and what came out.
/// A figure is null when the records needed for it are missing, so a blank means "not enough information", never zero.
/// </summary>
public sealed record BatchPerformanceDto(
    Guid CycleId, string Name, EnterpriseType Enterprise, string UnitName, CycleStatus Status, DateOnly StartDate, DateOnly? EndDate, int Days,
    int Started, int Current, int Deaths, decimal MortalityPercent,
    decimal TotalCost, decimal FeedCost, decimal Revenue, decimal Profit, decimal? CostPerHead,
    decimal FeedKg, bool FeedInOtherUnits, decimal KgSold, decimal? WeightGainKg,
    decimal? FeedConversion, decimal? CostPerKg, decimal? CostPerKgGain, decimal? PerHeadPerDay,
    IReadOnlyList<BatchOutputDto> Outputs);

public interface IPerformanceService
{
    Task<Result<IReadOnlyList<BatchPerformanceDto>>> BatchesAsync(Guid farmId, CancellationToken ct);
}

public sealed class PerformanceService(IAppDbContext db, IClock clock) : IPerformanceService
{
    private const int MaxWindowDays = 1096;
    private const int MaxBatches = 60;
    private const string FeedCategory = "Feed";

    public async Task<Result<IReadOnlyList<BatchPerformanceDto>>> BatchesAsync(Guid farmId, CancellationToken ct)
    {
        if (!await db.Farms.AnyAsync(f => f.Id == farmId, ct)) return Errors.NotFound("Farm not found.");

        var today = clock.Today;
        var cycles = await db.Cycles.AsNoTracking().Where(c => c.FarmId == farmId).ToListAsync(ct);
        if (cycles.Count == 0) return Result<IReadOnlyList<BatchPerformanceDto>>.Success([]);

        cycles = cycles
            .OrderBy(c => c.Status).ThenByDescending(c => c.EndDate ?? DateOnly.MaxValue).ThenBy(c => c.Name)
            .Take(MaxBatches).ToList();
        var ids = cycles.Select(c => c.Id).ToList();

        var from = cycles.Min(c => c.StartDate);
        var floor = today.AddDays(-(MaxWindowDays - 1));
        if (from < floor) from = floor;
        var to = cycles.Max(c => c.EndDate ?? today);
        if (to < today) to = today;
        var ledger = await CostLedger.BuildAsync(db, farmId, from, to, ct);

        var units = await db.Units.AsNoTracking().Where(u => u.FarmId == farmId).ToDictionaryAsync(u => u.Id, u => u.Name, ct);
        var events = await db.LivestockEvents.AsNoTracking().Where(e => ids.Contains(e.CycleId)).ToListAsync(ct);
        var sales = await db.Sales.AsNoTracking().Where(s => ids.Contains(s.CycleId)).ToListAsync(ct);
        var collections = await db.Collections.AsNoTracking().Where(c => c.CycleId != null && ids.Contains(c.CycleId.Value) && c.SaleId == null).ToListAsync(ct);

        var feedItems = await db.InventoryItems.AsNoTracking().Where(i => i.FarmId == farmId && i.Category == StockCategory.Feed).ToDictionaryAsync(i => i.Id, ct);
        var feedIds = feedItems.Keys.ToList();
        var feedUse = await db.StockMovements.AsNoTracking()
            .Where(m => m.Kind == StockMovementKind.Use && m.CycleId != null && ids.Contains(m.CycleId.Value) && feedIds.Contains(m.ItemId))
            .ToListAsync(ct);

        var animals = await db.Animals.AsNoTracking().Where(a => a.CycleId != null && ids.Contains(a.CycleId.Value)).ToListAsync(ct);
        var animalIds = animals.Select(a => a.Id).ToList();
        var weights = await db.AnimalWeights.AsNoTracking().Where(w => animalIds.Contains(w.AnimalId)).ToListAsync(ct);

        var rows = cycles.Select(c =>
        {
            var end = c.EndDate ?? today;
            var days = Math.Max(1, end.DayNumber - c.StartDate.DayNumber + 1);

            var mine = events.Where(e => e.CycleId == c.Id).ToList();
            int Sum(params LivestockEventKind[] kinds) => mine.Where(e => kinds.Contains(e.Kind)).Sum(e => e.Count);
            var hasHeads = c.Enterprise != EnterpriseType.Vegetable;
            var started = hasHeads ? (int)(c.HeadCount ?? 0) : 0;
            var everHad = started + Sum(LivestockEventKind.Birth, LivestockEventKind.Purchase);
            var deaths = Sum(LivestockEventKind.Death);
            var current = everHad - deaths - Sum(LivestockEventKind.Sold, LivestockEventKind.Slaughtered, LivestockEventKind.Lost);
            var mortality = everHad == 0 ? 0 : decimal.Round(deaths * 100m / everHad, 1);

            var lines = ledger.Lines.Where(l => l.CycleId == c.Id).ToList();
            var totalCost = Money.FromMinor(lines.Sum(l => l.AmountMinor));
            var feedCost = Money.FromMinor(lines
                .Where(l => string.Equals(ledger.Expenses[l.ExpenseId].Category, FeedCategory, StringComparison.OrdinalIgnoreCase))
                .Sum(l => l.AmountMinor));

            var mySales = sales.Where(s => s.CycleId == c.Id).ToList();
            var revenue = mySales.Sum(s => s.Amount);

            var myFeed = feedUse.Where(m => m.CycleId == c.Id).ToList();
            var feedKg = myFeed.Where(m => IsKg(feedItems[m.ItemId].Unit)).Sum(m => m.Quantity);
            var otherUnits = myFeed.Any(m => !IsKg(feedItems[m.ItemId].Unit));

            var kgSold = mySales.Where(s => IsKg(s.QuantityUnit)).Sum(s => s.Quantity);

            decimal? gain = null;
            foreach (var a in animals.Where(a => a.CycleId == c.Id))
            {
                var w = weights.Where(x => x.AnimalId == a.Id).OrderBy(x => x.WeighDate).ThenBy(x => x.CreatedAtUtc).ToList();
                if (w.Count >= 2) gain = (gain ?? 0) + (w[^1].Kg - w[0].Kg);
            }

            var groups = mySales
                .Select(s => (s.Product, Unit: s.QuantityUnit.Trim(), s.Quantity, s.Amount))
                .Concat(collections.Where(x => x.CycleId == c.Id).Select(x => (x.Product, Unit: x.Unit.Trim(), x.Quantity, Amount: 0m)))
                .GroupBy(x => (Product: x.Product.Trim().ToLowerInvariant(), Unit: x.Unit.ToLowerInvariant()))
                .Select(g => (Product: g.First().Product, Unit: g.First().Unit, Quantity: g.Sum(x => x.Quantity), Revenue: g.Sum(x => x.Amount)))
                .OrderByDescending(g => g.Revenue).ThenByDescending(g => g.Quantity)
                .ToList();
            var outputs = groups.Select((g, i) =>
                new BatchOutputDto(g.Product, g.Unit, g.Quantity, g.Revenue, i == 0, i == 0 && g.Quantity > 0 ? decimal.Round(totalCost / g.Quantity, 2) : null)).ToList();

            var produced = kgSold > 0 ? kgSold : gain is > 0 ? gain.Value : 0m;
            decimal? fcr = feedKg > 0 && produced > 0 ? decimal.Round(feedKg / produced, 2) : null;

            decimal? perHeadPerDay = null;
            if (outputs.Count > 0 && hasHeads && outputs[0].Unit.ToLowerInvariant() is not ("kg" or "head") && everHad > 0)
            {
                var avgHead = Math.Max(1m, (started + Math.Max(current, 0)) / 2m);
                perHeadPerDay = decimal.Round(outputs[0].Quantity / (avgHead * days), 3);
            }

            return new BatchPerformanceDto(
                c.Id, c.Name, c.Enterprise, units.GetValueOrDefault(c.UnitId) ?? "", c.Status, c.StartDate, c.EndDate, days,
                started, current, deaths, mortality,
                totalCost, feedCost, revenue, revenue - totalCost, everHad > 0 ? decimal.Round(totalCost / everHad, 2) : null,
                feedKg, otherUnits, kgSold, gain is null ? null : decimal.Round(gain.Value, 1),
                fcr, kgSold > 0 ? decimal.Round(totalCost / kgSold, 2) : null, gain is > 0 ? decimal.Round(totalCost / gain.Value, 2) : null,
                perHeadPerDay, outputs);
        }).ToList();

        return Result<IReadOnlyList<BatchPerformanceDto>>.Success(rows);
    }

    private static bool IsKg(string unit) => string.Equals(unit.Trim(), "kg", StringComparison.OrdinalIgnoreCase);
}
