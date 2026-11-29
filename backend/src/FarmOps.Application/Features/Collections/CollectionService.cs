using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using FarmOps.Application.Abstractions;
using FarmOps.Application.Common;
using FarmOps.Domain.Common;
using FarmOps.Domain.Entities;
using FarmOps.Domain.Enums;

namespace FarmOps.Application.Features.Collections;

public sealed record CreateCollectionRequest(
    Guid? Id,
    [Required] Guid FarmId,
    Guid? CycleId,
    DateOnly Date,
    CollectionKind Kind,
    [StringLength(80)] string? Product,
    [Range(0.001, 1_000_000)] decimal Quantity,
    [StringLength(20)] string? Unit,
    [StringLength(300)] string? Note,
    [StringLength(120)] string? Buyer,
    [Range(0, 1_000_000_000)] decimal? Rate,
    [Range(0, 1_000_000_000)] decimal? AmountReceived);

/// <summary>Money fields are null for workers: they can record cash received but do not see the books.</summary>
public sealed record CollectionDto(
    Guid Id, Guid FarmId, Guid? CycleId, string? CycleName, DateOnly Date, CollectionKind Kind, string Product,
    decimal Quantity, string Unit, string? Note, string RecordedBy, string? Buyer,
    decimal? Rate, decimal? Amount, decimal? Received, decimal? Due);

public sealed record CollectionTotalDto(string Product, string Unit, decimal Quantity);

public sealed record CollectionListDto(IReadOnlyList<CollectionDto> Items, IReadOnlyList<CollectionTotalDto> Totals);

public sealed record ProductRateDto(string Product, decimal Rate);

public sealed record BuyerSuggestionDto(string Name, IReadOnlyList<ProductRateDto> Rates);

public sealed record CollectionSuggestionsDto(IReadOnlyList<BuyerSuggestionDto> Buyers, IReadOnlyList<string> Vegetables);

public interface ICollectionService
{
    Task<Result<CollectionDto>> CreateAsync(CreateCollectionRequest request, CancellationToken ct);
    Task<Result<CollectionListDto>> ListAsync(Guid farmId, DateOnly? from, DateOnly? to, CancellationToken ct);
    Task<Result<CollectionSuggestionsDto>> SuggestionsAsync(Guid farmId, CancellationToken ct);
}

public sealed class CollectionService(IAppDbContext db, ICurrentUser currentUser, IClock clock) : ICollectionService
{
    private const int BackdateDays = 30;
    private const int DefaultDays = 14;
    private const int MaxRows = 500;

    public async Task<Result<CollectionDto>> CreateAsync(CreateCollectionRequest r, CancellationToken ct)
    {
        if (r.Id is { } id)
        {
            var existing = await db.Collections.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
            if (existing is not null) return Result<CollectionDto>.Success((await ToDtosAsync([existing], ct))[0]);
            if (await db.ExistsInAnyTenantAsync<CollectionEntry>(id, ct)) return Errors.Conflict("This id is already in use.");
        }

        if (!await db.Farms.AnyAsync(f => f.Id == r.FarmId, ct)) return Errors.NotFound("Farm not found.");
        var today = clock.Today;
        if (r.Date > today) return Errors.Validation("The date cannot be in the future.");
        if (r.Date < today.AddDays(-BackdateDays)) return Errors.Rule($"Entries can be at most {BackdateDays} days old.");

        var (product, unit) = Describe(r);
        if (string.IsNullOrWhiteSpace(product)) return Errors.Validation("Enter the name of what was collected.");

        ProductionCycle? cycle = null;
        if (r.CycleId is { } cycleId)
        {
            cycle = await db.Cycles.AsNoTracking().FirstOrDefaultAsync(c => c.Id == cycleId, ct);
            if (cycle is null || cycle.FarmId != r.FarmId) return Errors.NotFound("Cycle not found.");
        }

        var hasBuyer = !string.IsNullOrWhiteSpace(r.Buyer);
        if (!hasBuyer && ((r.Rate ?? 0) > 0 || (r.AmountReceived ?? 0) > 0))
            return Errors.Validation("Enter the buyer's name to record a rate or money received.");

        var name = await db.Users.AsNoTracking().Where(u => u.Id == currentUser.UserId).Select(u => u.DisplayName).FirstOrDefaultAsync(ct) ?? "";
        var entry = new CollectionEntry(
            currentUser.TenantId, r.Id, r.FarmId, cycle?.Id, r.Date, r.Kind, product, r.Quantity, unit, r.Note, currentUser.UserId, name);

        if (hasBuyer)
        {
            if (cycle is null) return Errors.Validation("Choose the cycle this was taken from, so the sale is counted in its profit.");
            if ((r.Rate ?? 0) <= 0) return Errors.Validation("Enter the rate per unit so the amount due can be worked out.");
            if (r.Date < cycle.StartDate) return Errors.Rule("A sale cannot be dated before the cycle started.");
            if (!Money.HasValidScale(r.Rate!.Value) || !Money.HasValidScale(r.AmountReceived ?? 0))
                return Errors.Validation("Money values can have at most 2 decimal places.");

            var amount = decimal.Round(r.Quantity * r.Rate.Value, Money.Scale, MidpointRounding.AwayFromZero);
            var received = r.AmountReceived ?? 0;
            if (received > amount)
                return Errors.Rule($"The money received cannot be more than the amount for this sale ({amount:0.##}).");

            var sale = new Sale(currentUser.TenantId, entry.Id, cycle.Id, r.Date, product, r.Quantity, unit, r.Rate.Value, r.Buyer, received);
            if (await db.ExistsInAnyTenantAsync<Sale>(sale.Id, ct)) return Errors.Conflict("This id is already in use.");
            db.Sales.Add(sale);
            entry.LinkSale(sale.Id);
        }

        db.Collections.Add(entry);
        await db.SaveChangesAsync(ct);
        return Result<CollectionDto>.Success((await ToDtosAsync([entry], ct))[0]);
    }

    public async Task<Result<CollectionListDto>> ListAsync(Guid farmId, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        if (!await db.Farms.AnyAsync(f => f.Id == farmId, ct)) return Errors.NotFound("Farm not found.");
        var end = to ?? clock.Today;
        var start = from ?? end.AddDays(-(DefaultDays - 1));

        var rows = await db.Collections.AsNoTracking()
            .Where(c => c.FarmId == farmId && c.EntryDate >= start && c.EntryDate <= end)
            .OrderByDescending(c => c.EntryDate).ThenByDescending(c => c.CreatedAtUtc)
            .Take(MaxRows).ToListAsync(ct);

        var totals = rows
            .GroupBy(c => (c.Product, c.Unit))
            .Select(g => new CollectionTotalDto(g.Key.Product, g.Key.Unit, g.Sum(c => c.Quantity)))
            .OrderBy(t => t.Product).ToList();
        return Result<CollectionListDto>.Success(new CollectionListDto(await ToDtosAsync(rows, ct), totals));
    }

    public async Task<Result<CollectionSuggestionsDto>> SuggestionsAsync(Guid farmId, CancellationToken ct)
    {
        if (!await db.Farms.AnyAsync(f => f.Id == farmId, ct)) return Errors.NotFound("Farm not found.");

        var cycleIds = await db.Cycles.AsNoTracking().Where(c => c.FarmId == farmId).Select(c => c.Id).ToListAsync(ct);
        var sales = await db.Sales.AsNoTracking()
            .Where(s => s.Buyer != null && cycleIds.Contains(s.CycleId))
            .OrderByDescending(s => s.SaleDate).ThenByDescending(s => s.CreatedAtUtc)
            .Take(400).ToListAsync(ct);

        var buyers = sales
            .GroupBy(s => s.Buyer!, StringComparer.OrdinalIgnoreCase)
            .Select(g => new BuyerSuggestionDto(
                g.First().Buyer!,
                g.GroupBy(s => s.Product, StringComparer.OrdinalIgnoreCase)
                    .Select(p => new ProductRateDto(p.First().Product, p.First().Rate)).ToList()))
            .OrderBy(b => b.Name).Take(50).ToList();

        var vegetableCycles = await db.Cycles.AsNoTracking()
            .Where(c => c.FarmId == farmId && c.Enterprise == EnterpriseType.Vegetable).Select(c => c.Id).ToListAsync(ct);
        var fromSales = sales.Where(s => vegetableCycles.Contains(s.CycleId)).Select(s => s.Product);
        var fromEntries = await db.Collections.AsNoTracking()
            .Where(c => c.FarmId == farmId && c.Kind == CollectionKind.Vegetable).Select(c => c.Product).Distinct().ToListAsync(ct);
        var vegetables = fromEntries.Concat(fromSales)
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(v => v, StringComparer.OrdinalIgnoreCase).Take(50).ToList();

        return Result<CollectionSuggestionsDto>.Success(new CollectionSuggestionsDto(buyers, vegetables));
    }

    private static (string Product, string Unit) Describe(CreateCollectionRequest r) => r.Kind switch
    {
        CollectionKind.Eggs => ("Eggs", "pcs"),
        CollectionKind.Milk => ("Milk", "liter"),
        CollectionKind.Vegetable => (r.Product ?? "", string.IsNullOrWhiteSpace(r.Unit) ? "kg" : r.Unit),
        _ => (r.Product ?? "", string.IsNullOrWhiteSpace(r.Unit) ? "unit" : r.Unit),
    };

    private async Task<List<CollectionDto>> ToDtosAsync(IReadOnlyList<CollectionEntry> rows, CancellationToken ct)
    {
        var canSeeMoney = currentUser.Role != UserRole.Worker;
        var cycleIds = rows.Where(r => r.CycleId is not null).Select(r => r.CycleId!.Value).Distinct().ToList();
        var cycleNames = await db.Cycles.AsNoTracking().Where(c => cycleIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var saleIds = rows.Where(r => r.SaleId is not null).Select(r => r.SaleId!.Value).ToList();
        var sales = await db.Sales.AsNoTracking().Where(s => saleIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, ct);

        return rows.Select(r =>
        {
            var sale = r.SaleId is { } sid && sales.TryGetValue(sid, out var s) ? s : null;
            return new CollectionDto(
                r.Id, r.FarmId, r.CycleId, r.CycleId is { } cid ? cycleNames.GetValueOrDefault(cid) : null, r.EntryDate, r.Kind,
                r.Product, r.Quantity, r.Unit, r.Note, r.RecordedByName, sale?.Buyer,
                canSeeMoney ? sale?.Rate : null, canSeeMoney ? sale?.Amount : null,
                canSeeMoney ? sale?.PaidAmount : null, canSeeMoney ? sale?.Due : null);
        }).ToList();
    }
}
