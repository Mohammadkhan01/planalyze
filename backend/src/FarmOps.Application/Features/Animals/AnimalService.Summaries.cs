using Microsoft.EntityFrameworkCore;
using FarmOps.Application.Common;
using FarmOps.Application.Features.Reports;
using FarmOps.Domain.Common;
using FarmOps.Domain.Entities;
using FarmOps.Domain.Enums;

namespace FarmOps.Application.Features.Animals;

public sealed partial class AnimalService
{
    private async Task<IReadOnlyList<AnimalListItemDto>> SummariesAsync(Guid farmId, IReadOnlyList<Animal> animals, CancellationToken ct)
    {
        if (animals.Count == 0) return [];
        var today = clock.Today;
        var single = animals.Count == 1 ? animals[0].Id : (Guid?)null;
        var farmAnimals = db.Animals.Where(a => a.FarmId == farmId).Select(a => a.Id);

        var weightQuery = db.AnimalWeights.AsNoTracking();
        var eventQuery = db.AnimalEvents.AsNoTracking();
        var milkQuery = db.AnimalMilks.AsNoTracking().Where(m => m.MilkDate >= today.AddDays(-6));
        if (single is { } one)
        {
            weightQuery = weightQuery.Where(w => w.AnimalId == one);
            eventQuery = eventQuery.Where(e => e.AnimalId == one);
            milkQuery = milkQuery.Where(m => m.AnimalId == one);
        }
        else
        {
            weightQuery = weightQuery.Where(w => farmAnimals.Contains(w.AnimalId));
            eventQuery = eventQuery.Where(e => farmAnimals.Contains(e.AnimalId));
            milkQuery = milkQuery.Where(m => farmAnimals.Contains(m.AnimalId));
        }
        var weights = (await weightQuery.ToListAsync(ct)).ToLookup(w => w.AnimalId);
        var events = (await eventQuery.Where(e => e.Kind != AnimalEventKind.Note).ToListAsync(ct)).ToLookup(e => e.AnimalId);
        var milk = (await milkQuery.ToListAsync(ct)).ToLookup(m => m.AnimalId);

        var cycleIds = animals.Where(a => a.CycleId != null).Select(a => a.CycleId!.Value).Distinct().ToList();
        var cycleNames = await db.Cycles.AsNoTracking().Where(c => cycleIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);

        var parentIds = animals.SelectMany(a => new[] { a.SireId, a.DamId }).Where(i => i != null).Select(i => i!.Value).Distinct().ToList();
        var parents = await db.Animals.AsNoTracking().Where(a => parentIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);

        string? Label(Guid? id, string? text) =>
            id is { } pid && parents.TryGetValue(pid, out var p) ? (string.IsNullOrWhiteSpace(p.Name) ? p.Tag : $"{p.Tag} ({p.Name})") : text;

        return animals.Select(a =>
        {
            var w = weights[a.Id].OrderBy(x => x.WeighDate).ThenBy(x => x.CreatedAtUtc).ToList();
            var latest = w.LastOrDefault();
            var gain = FattenPlanner.DailyGain(w.Select(x => (x.WeighDate, x.Kg)).ToList());

            var perDay = milk[a.Id].GroupBy(m => m.MilkDate).Select(g => g.Sum(m => m.Litres)).ToList();
            decimal? milkPerDay = perDay.Count == 0 ? null : decimal.Round(perDay.Average(), 1);

            var evs = events[a.Id].OrderBy(e => e.EventDate).ThenBy(e => e.CreatedAtUtc).ToList();
            var lastCalving = evs.LastOrDefault(e => e.Kind == AnimalEventKind.Calving);
            var lastBreeding = evs.LastOrDefault(e => e.Kind == AnimalEventKind.Breeding);
            DateOnly? expected = a.Status == AnimalStatus.Active && lastBreeding?.ExpectedCalving is { } due
                                 && (lastCalving is null || lastCalving.EventDate < lastBreeding.EventDate) ? due : null;
            int? daysInMilk = a.Status == AnimalStatus.Active && a.Sex == AnimalSex.Female && lastCalving is not null
                ? today.DayNumber - lastCalving.EventDate.DayNumber : null;

            int? ageMonths = a.BirthDate is { } b
                ? Math.Max(0, (today.Year - b.Year) * 12 + today.Month - b.Month - (today.Day < b.Day ? 1 : 0)) : null;

            return new AnimalListItemDto(
                a.Id, a.Tag, a.Name, a.Species, a.Sex, a.Breed, ageMonths, a.Purpose, a.Status,
                a.CycleId, a.CycleId is { } c ? cycleNames.GetValueOrDefault(c) : null,
                latest?.Kg, latest?.WeighDate, gain, milkPerDay, expected, daysInMilk,
                Label(a.SireId, a.SireText), Label(a.DamId, a.DamText));
        }).ToList();
    }

    public async Task<Result<EidPlanDto>> EidPlanAsync(Guid farmId, DateOnly targetDate, decimal? pricePerKg, decimal? assumedDailyGainKg, decimal? wantedKg, CancellationToken ct)
    {
        if (!IsFinance) return Errors.Rule("Only the owner or a manager can use the sale planner.");
        if (!await db.Farms.AnyAsync(f => f.Id == farmId, ct)) return Errors.NotFound("Farm not found.");
        var today = clock.Today;
        if (targetDate < today) return Errors.Validation("The sale date cannot be in the past.");
        if (targetDate > today.AddDays(730)) return Errors.Validation("The sale date can be at most two years away.");
        if (pricePerKg is < 0 || assumedDailyGainKg is < 0 || wantedKg is < 0) return Errors.Validation("Numbers cannot be negative.");

        var animals = await db.Animals.AsNoTracking()
            .Where(a => a.FarmId == farmId && a.Status == AnimalStatus.Active && a.Purpose == AnimalPurpose.Fattening)
            .OrderBy(a => a.Tag).ToListAsync(ct);
        var ids = animals.Select(a => a.Id).ToList();
        var farmAnimals = db.Animals.Where(a => a.FarmId == farmId).Select(a => a.Id);
        var weights = (await db.AnimalWeights.AsNoTracking().Where(w => farmAnimals.Contains(w.AnimalId)).ToListAsync(ct)).ToLookup(w => w.AnimalId);

        var cycleIds = animals.Where(a => a.CycleId != null).Select(a => a.CycleId!.Value).Distinct().ToList();
        var cycles = await db.Cycles.AsNoTracking().Where(c => cycleIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        var cycleEvents = (await db.LivestockEvents.AsNoTracking().Where(e => cycleIds.Contains(e.CycleId)).ToListAsync(ct)).ToLookup(e => e.CycleId);

        var runningPerHead = new Dictionary<Guid, decimal>();
        var recentPerHeadPerDay = new Dictionary<Guid, decimal>();
        if (cycles.Count > 0)
        {
            var floor = today.AddDays(-1095);
            var from = cycles.Values.Min(c => c.StartDate);
            if (from < floor) from = floor;
            var whole = await CostLedger.BuildAsync(db, farmId, from, today, ct);
            var recent = await CostLedger.BuildAsync(db, farmId, today.AddDays(-29), today, ct);

            foreach (var c in cycles.Values)
            {
                var ev = cycleEvents[c.Id].ToList();
                var everHad = (int)(c.HeadCount ?? 0) + ev.Where(e => e.Kind is LivestockEventKind.Birth or LivestockEventKind.Purchase).Sum(e => e.Count);
                var current = everHad - ev.Where(e => e.Kind is not (LivestockEventKind.Birth or LivestockEventKind.Purchase)).Sum(e => e.Count);
                long Running(Ledger l) => l.Lines.Where(x => x.CycleId == c.Id && !string.Equals(l.Expenses[x.ExpenseId].Category, StockingCategory, StringComparison.OrdinalIgnoreCase)).Sum(x => x.AmountMinor);
                runningPerHead[c.Id] = Money.FromMinor(Running(whole)) / Math.Max(1, everHad);
                recentPerHeadPerDay[c.Id] = Money.FromMinor(Running(recent)) / 30m / Math.Max(1, current);
            }
        }

        var daysToTarget = targetDate.DayNumber - today.DayNumber;
        var rows = animals.Select(a =>
        {
            var w = weights[a.Id].OrderBy(x => x.WeighDate).ThenBy(x => x.CreatedAtUtc).ToList();
            var latest = w.LastOrDefault();
            var gain = FattenPlanner.DailyGain(w.Select(x => (x.WeighDate, x.Kg)).ToList());
            var assumed = false;
            if (gain is null && latest is not null && assumedDailyGainKg is { } g) { gain = g; assumed = true; }

            decimal? projected = latest is not null && gain is { } adg ? FattenPlanner.ProjectedKg(latest.Kg, latest.WeighDate, targetDate, adg) : null;
            int? daysToWanted = latest is not null && wantedKg is { } want && gain is { } adg2 ? FattenPlanner.DaysToWeight(latest.Kg, want, adg2) : null;
            int? since = latest is null ? null : today.DayNumber - latest.WeighDate.DayNumber;

            decimal? expected = null;
            string? basis = null;
            if (a.TargetPrice is > 0) { expected = a.TargetPrice; basis = "target"; }
            else if (pricePerKg is > 0 && projected is { } kg) { expected = decimal.Round(kg * pricePerKg.Value, 2); basis = "per-kg"; }

            var cycle = a.CycleId is { } cid && cycles.ContainsKey(cid) ? cid : (Guid?)null;
            decimal? cost = a.PurchasePrice is null && cycle is null ? null : (a.PurchasePrice ?? 0) + (cycle is { } c1 ? runningPerHead.GetValueOrDefault(c1) : 0);
            decimal? extra = cycle is { } c2 ? decimal.Round(recentPerHeadPerDay.GetValueOrDefault(c2) * daysToTarget, 2) : null;
            if (cost is { } cs) cost = decimal.Round(cs, 2);
            decimal? profit = expected is { } ex && cost is { } cst ? ex - cst - (extra ?? 0) : null;

            var flag =
                latest is null ? "no-weight"
                : gain is null ? "needs-gain"
                : gain <= 0 ? "not-gaining"
                : since > WeighedAgainAfterDays ? "weigh-again"
                : wantedKg is { } wk && projected < wk ? "below-wanted"
                : "on-track";

            return new EidPlanRowDto(
                a.Id, a.Tag, a.Name, a.Species, cycle is { } c3 ? cycles[c3].Name : null,
                latest?.Kg, latest?.WeighDate, since, gain, assumed, projected, daysToWanted, expected, basis, cost, extra, profit, flag);
        }).ToList();

        var counted = rows.Where(r => r.ProjectedProfit is not null).ToList();
        return Result<EidPlanDto>.Success(new EidPlanDto(
            farmId, targetDate, daysToTarget, rows.Count, counted.Count,
            counted.Sum(r => r.ExpectedPrice!.Value), counted.Sum(r => (r.CostSoFar ?? 0) + (r.ExtraCost ?? 0)), counted.Sum(r => r.ProjectedProfit!.Value),
            rows.Count(r => r.Flag is "no-weight" or "weigh-again"), rows));
    }
}
