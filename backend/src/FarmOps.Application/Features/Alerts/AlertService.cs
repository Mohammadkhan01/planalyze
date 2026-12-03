using Microsoft.EntityFrameworkCore;
using FarmOps.Application.Abstractions;
using FarmOps.Application.Features.Accounts;
using FarmOps.Application.Common;
using FarmOps.Domain.Entities;
using FarmOps.Domain.Enums;

namespace FarmOps.Application.Features.Alerts;

/// <summary>
/// One thing that needs attention. The server sends facts (a kind and numbers), and the app words them in the
/// reader's language, so Bangla and English both read naturally.
/// </summary>
public sealed record AlertDto(string Kind, string Severity, string? Subject, string? Detail, decimal? Amount, int? Days, string Link);

public interface IAlertService
{
    Task<Result<IReadOnlyList<AlertDto>>> ListAsync(Guid farmId, CancellationToken ct);
}

public sealed class AlertService(IAppDbContext db, ICurrentUser currentUser, IClock clock, ISupplierService suppliers) : IAlertService
{
    private const string Warning = "warning";
    private const string Critical = "critical";

    private bool IsFinance => currentUser.Role is UserRole.Owner or UserRole.Manager;

    public async Task<Result<IReadOnlyList<AlertDto>>> ListAsync(Guid farmId, CancellationToken ct)
    {
        if (!await db.Farms.AnyAsync(f => f.Id == farmId, ct)) return Errors.NotFound("Farm not found.");

        var alerts = new List<AlertDto>();
        await MissedRoutineAsync(farmId, alerts, ct);
        await LowStockAsync(farmId, alerts, ct);
        await MortalityAsync(farmId, alerts, ct);
        await CalvingSoonAsync(farmId, alerts, ct);
        await WeighDueAsync(farmId, alerts, ct);

        if (IsFinance)
        {
            await OverdueCyclesAsync(farmId, alerts, ct);
            await OwingBuyersAsync(farmId, alerts, ct);
            await WagesDueAsync(farmId, alerts, ct);
            await OwingSuppliersAsync(farmId, alerts, ct);
        }

        var order = new[] { Critical, Warning };
        return Result<IReadOnlyList<AlertDto>>.Success(alerts.OrderBy(a => Array.IndexOf(order, a.Severity)).ToList());
    }

    private async Task MissedRoutineAsync(Guid farmId, List<AlertDto> alerts, CancellationToken ct)
    {
        var now = clock.LocalNow;
        var time = TimeOnly.FromDateTime(now);
        var today = DateOnly.FromDateTime(now);

        var tasks = await db.RoutineTasks.AsNoTracking().Where(t => t.FarmId == farmId && t.IsActive).ToListAsync(ct);
        var ids = tasks.Select(t => t.Id).ToList();
        var done = (await db.RoutineCompletions.AsNoTracking().Where(c => c.Date == today && ids.Contains(c.TaskId)).Select(c => c.TaskId).ToListAsync(ct)).ToHashSet();

        foreach (var t in tasks.Where(t => t.EndTime < time && !done.Contains(t.Id)).OrderBy(t => t.EndTime))
        {
            var late = (int)(time.ToTimeSpan() - t.EndTime.ToTimeSpan()).TotalMinutes;
            alerts.Add(new AlertDto("routine-missed", late >= 120 ? Critical : Warning, t.Title, t.EndTime.ToString("HH:mm"), null, late, "/routine"));
        }
    }

    private async Task LowStockAsync(Guid farmId, List<AlertDto> alerts, CancellationToken ct)
    {
        var items = await db.InventoryItems.AsNoTracking().Where(i => i.FarmId == farmId && i.IsActive && i.ReorderLevel > 0).ToListAsync(ct);
        var ids = items.Select(i => i.Id).ToList();
        var moves = await db.StockMovements.AsNoTracking().Where(m => ids.Contains(m.ItemId)).ToListAsync(ct);
        foreach (var i in items)
        {
            var balance = moves.Where(m => m.ItemId == i.Id).Sum(m => m.Delta);
            if (balance <= i.ReorderLevel)
                alerts.Add(new AlertDto("stock-low", balance <= 0 ? Critical : Warning, i.Name, i.Unit, balance, null, "/stock"));
        }
    }

    private async Task MortalityAsync(Guid farmId, List<AlertDto> alerts, CancellationToken ct)
    {
        var since = clock.Today.AddDays(-14);
        var cycles = await db.Cycles.AsNoTracking().Where(c => c.FarmId == farmId && c.Status == CycleStatus.Active && c.Enterprise != EnterpriseType.Vegetable).ToListAsync(ct);
        var ids = cycles.Select(c => c.Id).ToList();
        var events = await db.LivestockEvents.AsNoTracking().Where(e => ids.Contains(e.CycleId)).ToListAsync(ct);

        foreach (var c in cycles)
        {
            var mine = events.Where(e => e.CycleId == c.Id).ToList();
            var recentDeaths = mine.Where(e => e.Kind == LivestockEventKind.Death && e.EventDate >= since).Sum(e => e.Count);
            var everHad = (int)(c.HeadCount ?? 0) + mine.Where(e => e.Kind is LivestockEventKind.Birth or LivestockEventKind.Purchase).Sum(e => e.Count);
            if (recentDeaths < 2 || everHad == 0) continue;
            var percent = decimal.Round(recentDeaths * 100m / everHad, 1);
            if (percent >= 3) alerts.Add(new AlertDto("mortality-high", percent >= 8 ? Critical : Warning, c.Name, null, percent, recentDeaths, "/livestock"));
        }
    }

    private async Task OverdueCyclesAsync(Guid farmId, List<AlertDto> alerts, CancellationToken ct)
    {
        var today = clock.Today;
        var cycles = await db.Cycles.AsNoTracking()
            .Where(c => c.FarmId == farmId && c.Status == CycleStatus.Active && c.ExpectedEndDate != null && c.ExpectedEndDate < today).ToListAsync(ct);
        foreach (var c in cycles)
        {
            var days = today.DayNumber - c.ExpectedEndDate!.Value.DayNumber;
            alerts.Add(new AlertDto("cycle-overdue", days >= 14 ? Critical : Warning, c.Name, null, null, days, $"/activity"));
        }
    }

    private async Task OwingBuyersAsync(Guid farmId, List<AlertDto> alerts, CancellationToken ct)
    {
        var today = clock.Today;
        var cycleIds = await db.Cycles.AsNoTracking().Where(c => c.FarmId == farmId).Select(c => c.Id).ToListAsync(ct);
        var sales = await db.Sales.AsNoTracking().Where(s => s.Buyer != null && cycleIds.Contains(s.CycleId)).ToListAsync(ct);
        var payments = await db.BuyerPayments.AsNoTracking().Where(p => p.FarmId == farmId).ToListAsync(ct);

        foreach (var g in sales.GroupBy(s => s.Buyer!.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            var paidLater = payments.Where(p => string.Equals(p.Buyer.Trim(), g.Key, StringComparison.OrdinalIgnoreCase)).ToList();
            var due = g.Sum(s => s.Amount - s.PaidAmount) - paidLater.Sum(p => p.Amount);
            if (due <= 0) continue;

            var lastTouch = g.Select(s => s.SaleDate).Concat(paidLater.Select(p => p.PaymentDate)).Max();
            var days = today.DayNumber - lastTouch.DayNumber;
            if (days >= 7) alerts.Add(new AlertDto("buyer-due", days >= 30 ? Critical : Warning, g.Key, null, due, days, "/buyers"));
        }
    }

    private async Task WagesDueAsync(Guid farmId, List<AlertDto> alerts, CancellationToken ct)
    {
        var employees = await db.Employees.AsNoTracking().Where(e => e.FarmId == farmId && e.IsActive && e.DailyWage > 0).ToListAsync(ct);
        var ids = employees.Select(e => e.Id).ToList();
        var attendance = await db.Attendance.AsNoTracking().Where(a => ids.Contains(a.EmployeeId)).ToListAsync(ct);
        var payments = await db.WagePayments.AsNoTracking().Where(p => ids.Contains(p.EmployeeId)).ToListAsync(ct);
        foreach (var e in employees)
        {
            var balance = attendance.Where(a => a.EmployeeId == e.Id).Sum(a => a.Earned) - payments.Where(p => p.EmployeeId == e.Id).Sum(p => p.Amount);
            if (balance >= e.DailyWage * 7) alerts.Add(new AlertDto("wages-due", Warning, e.Name, null, balance, null, "/wages"));
        }
    }

    private async Task OwingSuppliersAsync(Guid farmId, List<AlertDto> alerts, CancellationToken ct)
    {
        var today = clock.Today;
        var balances = await suppliers.BalancesAsync(farmId, ct);
        foreach (var s in balances.Value ?? [])
        {
            if (s.Due <= 0) continue;
            var days = today.DayNumber - s.LastDate.DayNumber;
            if (days >= 30) alerts.Add(new AlertDto("supplier-due", days >= 60 ? Critical : Warning, s.Name, null, s.Due, days, "/suppliers"));
        }
    }

    private async Task CalvingSoonAsync(Guid farmId, List<AlertDto> alerts, CancellationToken ct)
    {
        var today = clock.Today;
        var cows = await db.Animals.AsNoTracking().Where(a => a.FarmId == farmId && a.Status == AnimalStatus.Active && a.Sex == AnimalSex.Female).ToListAsync(ct);
        var ids = cows.Select(c => c.Id).ToList();
        var events = (await db.AnimalEvents.AsNoTracking()
            .Where(e => ids.Contains(e.AnimalId) && (e.Kind == AnimalEventKind.Breeding || e.Kind == AnimalEventKind.Calving)).ToListAsync(ct)).ToLookup(e => e.AnimalId);

        foreach (var cow in cows)
        {
            var mine = events[cow.Id].OrderBy(e => e.EventDate).ThenBy(e => e.CreatedAtUtc).ToList();
            var breeding = mine.LastOrDefault(e => e.Kind == AnimalEventKind.Breeding);
            var calving = mine.LastOrDefault(e => e.Kind == AnimalEventKind.Calving);
            if (breeding?.ExpectedCalving is not { } due || (calving is not null && calving.EventDate >= breeding.EventDate)) continue;
            var days = due.DayNumber - today.DayNumber;
            if (days <= 14) alerts.Add(new AlertDto("calving-soon", days <= 3 ? Critical : Warning, string.IsNullOrWhiteSpace(cow.Name) ? cow.Tag : $"{cow.Tag} ({cow.Name})", null, null, days, $"/animals/{cow.Id}"));
        }
    }

    private async Task WeighDueAsync(Guid farmId, List<AlertDto> alerts, CancellationToken ct)
    {
        var cutoff = clock.Today.AddDays(-30);
        var animals = await db.Animals.AsNoTracking()
            .Where(a => a.FarmId == farmId && a.Status == AnimalStatus.Active && a.Purpose == AnimalPurpose.Fattening).ToListAsync(ct);
        var ids = animals.Select(a => a.Id).ToList();
        var latest = (await db.AnimalWeights.AsNoTracking().Where(w => ids.Contains(w.AnimalId)).ToListAsync(ct))
            .GroupBy(w => w.AnimalId).ToDictionary(g => g.Key, g => g.Max(w => w.WeighDate));

        var overdue = animals.Count(a => latest.TryGetValue(a.Id, out var d)
            ? d < cutoff
            : DateOnly.FromDateTime(a.CreatedAtUtc) < cutoff);
        if (overdue > 0) alerts.Add(new AlertDto("weigh-due", Warning, null, null, overdue, null, "/animals"));
    }
}
