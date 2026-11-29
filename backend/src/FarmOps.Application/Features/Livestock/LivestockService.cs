using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using FarmOps.Application.Abstractions;
using FarmOps.Application.Common;
using FarmOps.Domain.Common;
using FarmOps.Domain.Entities;
using FarmOps.Domain.Enums;

namespace FarmOps.Application.Features.Livestock;

public sealed record CreateLivestockEventRequest(
    Guid? Id,
    [Required] Guid CycleId,
    DateOnly Date,
    [EnumDataType(typeof(LivestockEventKind))] LivestockEventKind Kind,
    [Range(1, 1_000_000)] int Count,
    [StringLength(300)] string? Note,
    [StringLength(120)] string? Buyer,
    [Range(0, 1_000_000_000)] decimal? RatePerHead,
    [Range(0, 1_000_000_000)] decimal? AmountReceived);

/// <summary>Money fields are null for workers.</summary>
public sealed record LivestockEventDto(
    Guid Id, Guid CycleId, string CycleName, DateOnly Date, LivestockEventKind Kind, int Count, string? Note, string RecordedBy,
    string? Buyer, decimal? RatePerHead, decimal? Amount, bool CanDelete);

public sealed record LivestockSummaryDto(
    Guid CycleId, string Name, EnterpriseType Enterprise, string UnitName, int Started, int Births, int Purchases,
    int Deaths, int Sold, int OtherOut, int Current, decimal MortalityPercent);

public interface ILivestockService
{
    Task<Result<LivestockEventDto>> CreateAsync(CreateLivestockEventRequest request, CancellationToken ct);
    Task<Result<IReadOnlyList<LivestockEventDto>>> ListAsync(Guid? farmId, Guid? cycleId, int days, CancellationToken ct);
    Task<Result<IReadOnlyList<LivestockSummaryDto>>> SummaryAsync(Guid farmId, CancellationToken ct);
    Task<Result> DeleteAsync(Guid id, CancellationToken ct);
}

public sealed class LivestockService(IAppDbContext db, ICurrentUser currentUser, IClock clock) : ILivestockService
{
    private const int BackdateDays = 60;

    private static bool HasHeads(EnterpriseType type) => type != EnterpriseType.Vegetable;

    private bool CanSeeMoney => currentUser.Role is UserRole.Owner or UserRole.Manager;

    public async Task<Result<LivestockEventDto>> CreateAsync(CreateLivestockEventRequest r, CancellationToken ct)
    {
        if (r.Id is { } existingId)
        {
            var existing = await db.LivestockEvents.AsNoTracking().FirstOrDefaultAsync(e => e.Id == existingId, ct);
            if (existing is not null) return Result<LivestockEventDto>.Success((await ToDtosAsync([existing], ct))[0]);
            if (await db.ExistsInAnyTenantAsync<LivestockEvent>(existingId, ct)) return Errors.Conflict("This id is already in use.");
        }

        var cycle = await db.Cycles.AsNoTracking().FirstOrDefaultAsync(c => c.Id == r.CycleId, ct);
        if (cycle is null) return Errors.NotFound("Cycle not found.");
        if (!HasHeads(cycle.Enterprise)) return Errors.Rule("Vegetable plots do not have a head count.");
        if (cycle.Status != CycleStatus.Active) return Errors.Rule("This cycle is closed.");

        var today = clock.Today;
        if (r.Date > today) return Errors.Validation("The date cannot be in the future.");
        if (r.Date < today.AddDays(-BackdateDays)) return Errors.Rule($"Entries can be at most {BackdateDays} days old.");
        if (r.Date < cycle.StartDate) return Errors.Rule("This is dated before the cycle started.");

        var priced = r.Kind == LivestockEventKind.Sold && (r.RatePerHead ?? 0) > 0;
        if (r.Kind != LivestockEventKind.Sold && (!string.IsNullOrWhiteSpace(r.Buyer) || r.RatePerHead is not null || r.AmountReceived is not null))
            return Errors.Validation("A price and buyer only apply when animals are sold.");
        if (!priced && (!string.IsNullOrWhiteSpace(r.Buyer) || (r.AmountReceived ?? 0) > 0))
            return Errors.Validation("Enter the price per head to record a sale to a buyer.");

        var current = await CurrentCountAsync(cycle, ct);
        var delta = r.Kind is LivestockEventKind.Birth or LivestockEventKind.Purchase ? r.Count : -r.Count;
        if (current + delta < 0) return Errors.Rule($"Only {current} are recorded in this cycle, so {r.Count} cannot leave it.");

        var name = await db.Users.AsNoTracking().Where(u => u.Id == currentUser.UserId).Select(u => u.DisplayName).FirstOrDefaultAsync(ct) ?? "";
        var entry = new LivestockEvent(currentUser.TenantId, r.Id, cycle.Id, r.Date, r.Kind, r.Count, r.Note, currentUser.UserId, name);

        if (priced)
        {
            var rate = r.RatePerHead!.Value;
            if (!Money.HasValidScale(rate) || !Money.HasValidScale(r.AmountReceived ?? 0))
                return Errors.Validation("Money values can have at most 2 decimal places.");
            var amount = decimal.Round(r.Count * rate, Money.Scale, MidpointRounding.AwayFromZero);
            var received = r.AmountReceived ?? 0;
            if (received > amount) return Errors.Rule($"The money received cannot be more than the amount for this sale ({amount:0.##}).");

            var sale = new Sale(currentUser.TenantId, entry.Id, cycle.Id, r.Date, cycle.Enterprise.ToString(), r.Count, "head", rate, r.Buyer, received);
            if (await db.ExistsInAnyTenantAsync<Sale>(sale.Id, ct)) return Errors.Conflict("This id is already in use.");
            db.Sales.Add(sale);
            entry.LinkSale(sale.Id);
        }

        db.LivestockEvents.Add(entry);
        await db.SaveChangesAsync(ct);
        return Result<LivestockEventDto>.Success((await ToDtosAsync([entry], ct))[0]);
    }

    public async Task<Result<IReadOnlyList<LivestockEventDto>>> ListAsync(Guid? farmId, Guid? cycleId, int days, CancellationToken ct)
    {
        days = Math.Clamp(days, 1, 365);
        var from = clock.Today.AddDays(-days);
        var q = db.LivestockEvents.AsNoTracking().Where(e => e.EventDate >= from);
        if (cycleId is { } c) q = q.Where(e => e.CycleId == c);
        if (farmId is { } f)
        {
            var cycleIds = db.Cycles.Where(x => x.FarmId == f).Select(x => x.Id);
            q = q.Where(e => cycleIds.Contains(e.CycleId));
        }
        var rows = await q.OrderByDescending(e => e.EventDate).ThenByDescending(e => e.CreatedAtUtc).Take(300).ToListAsync(ct);
        return Result<IReadOnlyList<LivestockEventDto>>.Success(await ToDtosAsync(rows, ct));
    }

    public async Task<Result<IReadOnlyList<LivestockSummaryDto>>> SummaryAsync(Guid farmId, CancellationToken ct)
    {
        if (!await db.Farms.AnyAsync(f => f.Id == farmId, ct)) return Errors.NotFound("Farm not found.");

        var cycles = await db.Cycles.AsNoTracking()
            .Where(c => c.FarmId == farmId && c.Status == CycleStatus.Active && c.Enterprise != EnterpriseType.Vegetable)
            .OrderBy(c => c.Enterprise).ThenBy(c => c.Name).ToListAsync(ct);
        var ids = cycles.Select(c => c.Id).ToList();
        var events = await db.LivestockEvents.AsNoTracking().Where(e => ids.Contains(e.CycleId)).ToListAsync(ct);
        var units = await db.Units.AsNoTracking().Where(u => u.FarmId == farmId).ToDictionaryAsync(u => u.Id, u => u.Name, ct);

        var rows = cycles.Select(c =>
        {
            var mine = events.Where(e => e.CycleId == c.Id).ToList();
            int Sum(params LivestockEventKind[] kinds) => mine.Where(e => kinds.Contains(e.Kind)).Sum(e => e.Count);
            var started = (int)(c.HeadCount ?? 0);
            var births = Sum(LivestockEventKind.Birth);
            var purchases = Sum(LivestockEventKind.Purchase);
            var deaths = Sum(LivestockEventKind.Death);
            var sold = Sum(LivestockEventKind.Sold);
            var other = Sum(LivestockEventKind.Slaughtered, LivestockEventKind.Lost);
            var everHad = started + births + purchases;
            var mortality = everHad == 0 ? 0 : decimal.Round(deaths * 100m / everHad, 1);
            return new LivestockSummaryDto(c.Id, c.Name, c.Enterprise, units.GetValueOrDefault(c.UnitId) ?? "", started, births, purchases,
                deaths, sold, other, everHad - deaths - sold - other, mortality);
        }).ToList();
        return Result<IReadOnlyList<LivestockSummaryDto>>.Success(rows);
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken ct)
    {
        var e = await db.LivestockEvents.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (e is null) return Result.Failure(Errors.NotFound("Entry not found."));
        if (e.SaleId is not null) return Result.Failure(Errors.Rule("This entry created a sale, so it cannot be deleted. Record a correction instead."));
        if (e.EventDate < clock.Today.AddDays(-7)) return Result.Failure(Errors.Rule("Only entries from the last 7 days can be deleted."));

        var cycle = await db.Cycles.AsNoTracking().FirstAsync(c => c.Id == e.CycleId, ct);
        if (await CurrentCountAsync(cycle, ct) - e.Delta < 0)
            return Result.Failure(Errors.Rule("Deleting this would make the head count negative."));

        db.LivestockEvents.Remove(e);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    private async Task<int> CurrentCountAsync(ProductionCycle cycle, CancellationToken ct)
    {
        var events = await db.LivestockEvents.AsNoTracking().Where(e => e.CycleId == cycle.Id).ToListAsync(ct);
        return (int)(cycle.HeadCount ?? 0) + events.Sum(e => e.Delta);
    }

    private async Task<IReadOnlyList<LivestockEventDto>> ToDtosAsync(IReadOnlyList<LivestockEvent> rows, CancellationToken ct)
    {
        var cycleIds = rows.Select(r => r.CycleId).Distinct().ToList();
        var names = await db.Cycles.AsNoTracking().Where(c => cycleIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var saleIds = rows.Where(r => r.SaleId != null).Select(r => r.SaleId!.Value).ToList();
        var sales = await db.Sales.AsNoTracking().Where(s => saleIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, ct);
        var weekAgo = clock.Today.AddDays(-7);

        return rows.Select(r =>
        {
            var sale = r.SaleId is { } sid ? sales.GetValueOrDefault(sid) : null;
            var showMoney = CanSeeMoney && sale is not null;
            return new LivestockEventDto(
                r.Id, r.CycleId, names.GetValueOrDefault(r.CycleId) ?? "", r.EventDate, r.Kind, r.Count, r.Note, r.RecordedByName,
                sale?.Buyer, showMoney ? sale!.Rate : null, showMoney ? sale!.Amount : null,
                CanSeeMoney && r.SaleId is null && r.EventDate >= weekAgo);
        }).ToList();
    }
}
