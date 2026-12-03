using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using FarmOps.Application.Abstractions;
using FarmOps.Application.Common;
using FarmOps.Domain.Common;
using FarmOps.Domain.Entities;
using FarmOps.Domain.Enums;

namespace FarmOps.Application.Features.Stock;

public sealed record StockItemRequest(
    Guid? Id,
    [Required] Guid FarmId,
    [Required, StringLength(80, MinimumLength = 1)] string Name,
    [EnumDataType(typeof(StockCategory))] StockCategory Category,
    [Required, StringLength(20, MinimumLength = 1)] string Unit,
    [Range(0, 100_000_000)] decimal ReorderLevel);

public sealed record StockItemUpdateRequest(
    [Required, StringLength(80, MinimumLength = 1)] string Name,
    [EnumDataType(typeof(StockCategory))] StockCategory Category,
    [Required, StringLength(20, MinimumLength = 1)] string Unit,
    [Range(0, 100_000_000)] decimal ReorderLevel);

public sealed record StockItemDto(
    Guid Id, Guid FarmId, string Name, StockCategory Category, string Unit, decimal ReorderLevel, decimal Balance, bool IsLow, DateOnly? LastMovement);

public sealed record CreateStockMovementRequest(
    Guid? Id,
    [Required] Guid ItemId,
    DateOnly Date,
    [EnumDataType(typeof(StockMovementKind))] StockMovementKind Kind,
    [Range(-100_000_000, 100_000_000)] decimal Quantity,
    [Range(0, 1_000_000_000)] decimal? TotalCost,
    Guid? CycleId,
    [StringLength(300)] string? Note,
    [StringLength(120)] string? Supplier,
    bool RecordAsExpense = true,
    /// <summary>How much of the price was paid now. Empty means all of it; the rest is owed to the supplier.</summary>
    [Range(0, 1_000_000_000)] decimal? PaidNow = null,
    Guid? AccountId = null);

/// <summary>TotalCost is null for workers.</summary>
public sealed record StockMovementDto(
    Guid Id, Guid ItemId, string ItemName, DateOnly Date, StockMovementKind Kind, decimal Quantity, string Unit,
    decimal? TotalCost, string? CycleName, string? Note, string RecordedBy, bool BookedAsExpense);

public interface IStockService
{
    Task<Result<IReadOnlyList<StockItemDto>>> ListAsync(Guid farmId, CancellationToken ct);
    Task<Result<StockItemDto>> CreateItemAsync(StockItemRequest request, CancellationToken ct);
    Task<Result<StockItemDto>> UpdateItemAsync(Guid id, StockItemUpdateRequest request, CancellationToken ct);
    Task<Result> RetireItemAsync(Guid id, CancellationToken ct);
    Task<Result<StockMovementDto>> RecordAsync(CreateStockMovementRequest request, CancellationToken ct);
    Task<Result<IReadOnlyList<StockMovementDto>>> HistoryAsync(Guid farmId, Guid? itemId, int days, CancellationToken ct);
}

public sealed class StockService(IAppDbContext db, ICurrentUser currentUser, IClock clock) : IStockService
{
    private const int BackdateDays = 60;

    private bool IsFinance => currentUser.Role is UserRole.Owner or UserRole.Manager;

    public async Task<Result<IReadOnlyList<StockItemDto>>> ListAsync(Guid farmId, CancellationToken ct)
    {
        if (!await db.Farms.AnyAsync(f => f.Id == farmId, ct)) return Errors.NotFound("Farm not found.");
        var items = await db.InventoryItems.AsNoTracking().Where(i => i.FarmId == farmId && i.IsActive).OrderBy(i => i.Category).ThenBy(i => i.Name).ToListAsync(ct);
        var ids = items.Select(i => i.Id).ToList();
        var moves = await db.StockMovements.AsNoTracking().Where(m => ids.Contains(m.ItemId)).ToListAsync(ct);
        var rows = items.Select(i => ToDto(i, moves.Where(m => m.ItemId == i.Id).ToList())).ToList();
        return Result<IReadOnlyList<StockItemDto>>.Success(rows);
    }

    public async Task<Result<StockItemDto>> CreateItemAsync(StockItemRequest r, CancellationToken ct)
    {
        if (!await db.Farms.AnyAsync(f => f.Id == r.FarmId, ct)) return Errors.NotFound("Farm not found.");
        if (await db.InventoryItems.AnyAsync(i => i.FarmId == r.FarmId && i.IsActive && i.Name.ToLower() == r.Name.Trim().ToLower(), ct))
            return Errors.Conflict("An item with this name already exists.");
        if (r.Id is { } id && await db.ExistsInAnyTenantAsync<InventoryItem>(id, ct)) return Errors.Conflict("This id is already in use.");

        InventoryItem item;
        try
        {
            item = new InventoryItem(currentUser.TenantId, r.Id, r.FarmId, r.Name, r.Category, r.Unit, r.ReorderLevel);
        }
        catch (DomainException ex)
        {
            return Errors.Validation(ex.Message);
        }
        db.InventoryItems.Add(item);
        await db.SaveChangesAsync(ct);
        return Result<StockItemDto>.Success(ToDto(item, []));
    }

    public async Task<Result<StockItemDto>> UpdateItemAsync(Guid id, StockItemUpdateRequest r, CancellationToken ct)
    {
        var item = await db.InventoryItems.FirstOrDefaultAsync(i => i.Id == id && i.IsActive, ct);
        if (item is null) return Errors.NotFound("Item not found.");
        try
        {
            item.Update(r.Name, r.Category, r.Unit, r.ReorderLevel);
        }
        catch (DomainException ex)
        {
            return Errors.Validation(ex.Message);
        }
        await db.SaveChangesAsync(ct);
        var moves = await db.StockMovements.AsNoTracking().Where(m => m.ItemId == id).ToListAsync(ct);
        return Result<StockItemDto>.Success(ToDto(item, moves));
    }

    public async Task<Result> RetireItemAsync(Guid id, CancellationToken ct)
    {
        var item = await db.InventoryItems.FirstOrDefaultAsync(i => i.Id == id && i.IsActive, ct);
        if (item is null) return Result.Failure(Errors.NotFound("Item not found."));
        item.Retire();
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result<StockMovementDto>> RecordAsync(CreateStockMovementRequest r, CancellationToken ct)
    {
        if (r.Id is { } existingId)
        {
            var existing = await db.StockMovements.AsNoTracking().FirstOrDefaultAsync(m => m.Id == existingId, ct);
            if (existing is not null) return Result<StockMovementDto>.Success((await ToDtosAsync([existing], ct))[0]);
            if (await db.ExistsInAnyTenantAsync<StockMovement>(existingId, ct)) return Errors.Conflict("This id is already in use.");
        }

        if (r.Kind != StockMovementKind.Use && !IsFinance)
            return Errors.Rule("Only the owner or a manager can record purchases and corrections. You can record what was used.");

        var item = await db.InventoryItems.FirstOrDefaultAsync(i => i.Id == r.ItemId && i.IsActive, ct);
        if (item is null) return Errors.NotFound("Item not found.");

        var today = clock.Today;
        if (r.Date > today) return Errors.Validation("The date cannot be in the future.");
        if (r.Date < today.AddDays(-BackdateDays)) return Errors.Rule($"Entries can be at most {BackdateDays} days old.");
        if (r.Kind != StockMovementKind.Adjust && r.Quantity <= 0) return Errors.Validation("The quantity must be greater than zero.");
        if (r.Kind != StockMovementKind.In && r.TotalCost is not null) return Errors.Validation("A cost only applies when stock comes in.");
        if (r.Kind != StockMovementKind.In && (r.PaidNow is not null || r.AccountId is not null)) return Errors.Validation("Payment details only apply when stock is bought.");
        if (r.PaidNow is { } paid && paid > (r.TotalCost ?? 0)) return Errors.Validation("The amount paid now cannot be more than the price.");
        if (r.AccountId is { } accountId && !await db.MoneyAccounts.AnyAsync(a => a.Id == accountId && a.FarmId == item.FarmId && a.IsActive, ct))
            return Errors.Validation("The account does not belong to this farm.");

        if (r.CycleId is { } cycleId)
        {
            if (r.Kind != StockMovementKind.Use) return Errors.Validation("A cycle only applies when stock is used.");
            var cycle = await db.Cycles.AsNoTracking().FirstOrDefaultAsync(c => c.Id == cycleId, ct);
            if (cycle is null || cycle.FarmId != item.FarmId) return Errors.NotFound("Cycle not found.");
        }

        var balance = (await db.StockMovements.AsNoTracking().Where(m => m.ItemId == item.Id).ToListAsync(ct)).Sum(m => m.Delta);
        var delta = r.Kind == StockMovementKind.Use ? -r.Quantity : r.Quantity;
        if (balance + delta < 0)
            return Errors.Rule($"Only {balance:0.###} {item.Unit} of {item.Name} is in stock.");

        var name = await db.Users.AsNoTracking().Where(u => u.Id == currentUser.UserId).Select(u => u.DisplayName).FirstOrDefaultAsync(ct) ?? "";
        StockMovement move;
        try
        {
            move = new StockMovement(currentUser.TenantId, r.Id, item.Id, r.Date, r.Kind, r.Quantity, r.TotalCost, r.CycleId, r.Note, currentUser.UserId, name);

            if (r.Kind == StockMovementKind.In && r.RecordAsExpense && (r.TotalCost ?? 0) > 0)
            {
                var expense = new Expense(
                    currentUser.TenantId, move.Id, item.FarmId, ExpenseScope.Farm, null, null, null,
                    ExpenseCategories.Normalize(item.Category.ToString()), ExpenseNature.Operating, AllocationMethod.Equal, r.TotalCost!.Value,
                    r.Date, r.Date, r.Date, r.Supplier, $"Stock purchase: {r.Quantity:0.###} {item.Unit} {item.Name}",
                    onCredit: r.PaidNow is { } now ? r.TotalCost!.Value - now : 0m, accountId: r.AccountId);
                if (await db.ExistsInAnyTenantAsync<Expense>(expense.Id, ct)) return Errors.Conflict("This id is already in use.");
                db.Expenses.Add(expense);
                move.LinkExpense(expense.Id);
            }
        }
        catch (DomainException ex)
        {
            return Errors.Validation(ex.Message);
        }

        db.StockMovements.Add(move);
        await db.SaveChangesAsync(ct);
        return Result<StockMovementDto>.Success((await ToDtosAsync([move], ct))[0]);
    }

    public async Task<Result<IReadOnlyList<StockMovementDto>>> HistoryAsync(Guid farmId, Guid? itemId, int days, CancellationToken ct)
    {
        days = Math.Clamp(days, 1, 365);
        var from = clock.Today.AddDays(-days);
        var itemIds = db.InventoryItems.Where(i => i.FarmId == farmId).Select(i => i.Id);
        var q = db.StockMovements.AsNoTracking().Where(m => m.MovementDate >= from && itemIds.Contains(m.ItemId));
        if (itemId is { } id) q = q.Where(m => m.ItemId == id);
        var rows = await q.OrderByDescending(m => m.MovementDate).ThenByDescending(m => m.CreatedAtUtc).Take(300).ToListAsync(ct);
        return Result<IReadOnlyList<StockMovementDto>>.Success(await ToDtosAsync(rows, ct));
    }

    private static StockItemDto ToDto(InventoryItem i, IReadOnlyList<StockMovement> moves)
    {
        var balance = moves.Sum(m => m.Delta);
        return new StockItemDto(i.Id, i.FarmId, i.Name, i.Category, i.Unit, i.ReorderLevel, balance,
            i.ReorderLevel > 0 && balance <= i.ReorderLevel, moves.Count == 0 ? null : moves.Max(m => m.MovementDate));
    }

    private async Task<IReadOnlyList<StockMovementDto>> ToDtosAsync(IReadOnlyList<StockMovement> rows, CancellationToken ct)
    {
        var itemIds = rows.Select(r => r.ItemId).Distinct().ToList();
        var items = await db.InventoryItems.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct);
        var cycleIds = rows.Where(r => r.CycleId != null).Select(r => r.CycleId!.Value).Distinct().ToList();
        var cycles = await db.Cycles.AsNoTracking().Where(c => cycleIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        return rows.Select(r =>
        {
            var item = items.GetValueOrDefault(r.ItemId);
            return new StockMovementDto(r.Id, r.ItemId, item?.Name ?? "", r.MovementDate, r.Kind, r.Quantity, item?.Unit ?? "",
                IsFinance ? r.TotalCost : null, r.CycleId is { } c ? cycles.GetValueOrDefault(c) : null, r.Note, r.RecordedByName, r.ExpenseId is not null);
        }).ToList();
    }
}
