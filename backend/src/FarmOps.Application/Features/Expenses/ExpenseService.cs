using Microsoft.EntityFrameworkCore;
using FarmOps.Application.Abstractions;
using FarmOps.Application.Common;
using FarmOps.Domain.Allocation;
using FarmOps.Domain.Common;
using FarmOps.Domain.Entities;
using FarmOps.Domain.Enums;

namespace FarmOps.Application.Features.Expenses;

public interface IExpenseService
{
    Task<Result<PagedResult<ExpenseDto>>> ListAsync(ExpenseQuery query, CancellationToken ct);
    Task<Result<ExpenseDto>> CreateAsync(CreateExpenseRequest request, CancellationToken ct);
    Task<Result<ExpenseDto>> AdjustAsync(Guid id, AdjustExpenseRequest request, CancellationToken ct);
    Task<Result<ExpenseAllocationDto>> GetAllocationAsync(Guid id, CancellationToken ct);
    IReadOnlyList<ExpenseCategoryDto> Categories();
}

public sealed class ExpenseService(IAppDbContext db, ICurrentUser currentUser, IClock clock) : IExpenseService
{
    private const int MaxCoverageDays = 731;
    private static readonly AllocationEngine Engine = new();

    public async Task<Result<PagedResult<ExpenseDto>>> ListAsync(ExpenseQuery query, CancellationToken ct)
    {
        query = query.Normalized();
        var q = db.Expenses.AsNoTracking().AsQueryable();
        if (query.FarmId is { } farm) q = q.Where(e => e.FarmId == farm);
        if (query.From is { } from) q = q.Where(e => e.ExpenseDate >= from);
        if (query.To is { } to) q = q.Where(e => e.ExpenseDate <= to);
        if (!string.IsNullOrWhiteSpace(query.Category)) q = q.Where(e => e.Category == query.Category);
        if (query.Nature is { } nature) q = q.Where(e => e.Nature == nature);

        var total = await q.CountAsync(ct);
        var rows = await q
            .OrderByDescending(e => e.ExpenseDate).ThenByDescending(e => e.CreatedAtUtc)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .ToListAsync(ct);

        var unitIds = rows.Where(e => e.UnitId != null).Select(e => e.UnitId!.Value).Distinct().ToList();
        var cycleIds = rows.Where(e => e.CycleId != null).Select(e => e.CycleId!.Value).Distinct().ToList();
        var unitNames = await db.Units.AsNoTracking().Where(u => unitIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Name, ct);
        var cycleNames = await db.Cycles.AsNoTracking().Where(c => cycleIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);

        var rowIds = rows.Select(e => e.Id).ToList();
        var attachmentCounts = await db.ExpenseAttachments.AsNoTracking()
            .Where(a => rowIds.Contains(a.ExpenseId))
            .GroupBy(a => a.ExpenseId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

        var dtos = rows.Select(e => ToDto(
            e,
            e.UnitId is { } u ? unitNames.GetValueOrDefault(u) : null,
            e.CycleId is { } c ? cycleNames.GetValueOrDefault(c) : null,
            attachmentCounts.GetValueOrDefault(e.Id))).ToList();
        return Result<PagedResult<ExpenseDto>>.Success(new PagedResult<ExpenseDto>(dtos, query.Page, query.PageSize, total));
    }

    public async Task<Result<ExpenseDto>> CreateAsync(CreateExpenseRequest r, CancellationToken ct)
    {
        if (r.Id is { } existingId)
        {
            var existing = await FindExistingAsync(existingId, ct);
            if (existing.Error is not null) return existing.Error;
            if (existing.Expense is not null) return Result<ExpenseDto>.Success(await ToDtoAsync(existing.Expense, ct));
        }

        if (!ExpenseCategories.IsValid(r.Category)) return Errors.Validation($"Unknown category '{r.Category}'.");
        var farmOk = await db.Farms.AnyAsync(f => f.Id == r.FarmId, ct);
        if (!farmOk) return Errors.NotFound("Farm not found.");

        if (r.UnitId is { } unitId && !await db.Units.AnyAsync(u => u.Id == unitId && u.FarmId == r.FarmId, ct))
            return Errors.Validation("The unit does not belong to this farm.");
        if (r.CycleId is { } cycleId && !await db.Cycles.AnyAsync(c => c.Id == cycleId && c.FarmId == r.FarmId, ct))
            return Errors.Validation("The cycle does not belong to this farm.");

        if (r.AccountId is { } accountId && !await db.MoneyAccounts.AnyAsync(a => a.Id == accountId && a.FarmId == r.FarmId && a.IsActive, ct))
            return Errors.Validation("The account does not belong to this farm.");

        var start = r.CoverageStart ?? r.ExpenseDate;
        var end = r.CoverageEnd ?? r.CoverageStart ?? r.ExpenseDate;
        if (end.DayNumber - start.DayNumber + 1 > MaxCoverageDays)
            return Errors.Validation($"Coverage can span at most {MaxCoverageDays} days.");
        if (r.ExpenseDate > clock.Today.AddDays(1))
            return Errors.Validation("Expense date cannot be in the future.");

        var expense = new Expense(
            currentUser.TenantId, r.Id, r.FarmId, r.Scope, r.Enterprise, r.UnitId, r.CycleId,
            ExpenseCategories.Normalize(r.Category), r.Nature, r.Method, r.Amount,
            r.ExpenseDate, start, end, r.Vendor, r.Note, onCredit: r.OnCredit ?? 0m, accountId: r.AccountId);

        db.Expenses.Add(expense);
        await db.SaveChangesAsync(ct);
        return Result<ExpenseDto>.Success(await ToDtoAsync(expense, ct));
    }

    public async Task<Result<ExpenseDto>> AdjustAsync(Guid id, AdjustExpenseRequest r, CancellationToken ct)
    {
        if (r.Id is { } existingId)
        {
            var existing = await FindExistingAsync(existingId, ct);
            if (existing.Error is not null) return existing.Error;
            if (existing.Expense is not null) return Result<ExpenseDto>.Success(await ToDtoAsync(existing.Expense, ct));
        }

        var original = await db.Expenses.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct);
        if (original is null) return Errors.NotFound("Expense not found.");
        if (r.Delta == 0) return Errors.Validation("The correction cannot be zero.");

        var adjustment = original.CreateAdjustment(r.Delta, r.Note, r.Id);
        db.Expenses.Add(adjustment);
        await db.SaveChangesAsync(ct);
        return Result<ExpenseDto>.Success(await ToDtoAsync(adjustment, ct));
    }

    public async Task<Result<ExpenseAllocationDto>> GetAllocationAsync(Guid id, CancellationToken ct)
    {
        var expense = await db.Expenses.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct);
        if (expense is null) return Errors.NotFound("Expense not found.");

        if (expense.Nature != ExpenseNature.Operating)
        {
            return Result<ExpenseAllocationDto>.Success(new ExpenseAllocationDto(
                expense.Id, expense.Amount, expense.Method, expense.Scope,
                $"{expense.Nature} spending is recorded but not charged to any cycle's profit and loss.", [], 0m));
        }

        var cycles = await db.Cycles.AsNoTracking().Where(c => c.FarmId == expense.FarmId).ToListAsync(ct);
        var slices = cycles.Select(Slices.From).ToList();
        var units = await db.Units.AsNoTracking().Where(u => u.FarmId == expense.FarmId).ToDictionaryAsync(u => u.Id, ct);
        var withArea = slices.Select(s => s with { Area = units.GetValueOrDefault(s.UnitId)?.Area }).ToList();

        var lines = Engine.Allocate([Slices.ToAllocatable(expense)], withArea);
        var byId = cycles.ToDictionary(c => c.Id);
        var dtoLines = lines
            .OrderBy(l => l.CycleId is null).ThenBy(l => l.CycleId is { } c ? byId[c].Name : "")
            .Select(l => new AllocationLineDto(
                l.CycleId,
                l.CycleId is { } c ? byId[c].Name : null,
                l.CycleId is { } c2 ? byId[c2].Enterprise : null,
                Money.FromMinor(l.AmountMinor), l.Days, l.CycleId is null))
            .ToList();

        return Result<ExpenseAllocationDto>.Success(new ExpenseAllocationDto(
            expense.Id, expense.Amount, expense.Method, expense.Scope, Explain(expense),
            dtoLines, dtoLines.Sum(l => l.Amount)));
    }

    public IReadOnlyList<ExpenseCategoryDto> Categories() =>
        ExpenseCategories.All.Select(c => new ExpenseCategoryDto(c.Key, c.English, c.Bangla)).ToList();

    private async Task<(Expense? Expense, Error? Error)> FindExistingAsync(Guid id, CancellationToken ct)
    {
        var own = await db.Expenses.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct);
        if (own is not null) return (own, null);

        return await db.ExistsInAnyTenantAsync<Expense>(id, ct)
            ? (null, Errors.Conflict("This id is already in use."))
            : (null, null);
    }

    private async Task<ExpenseDto> ToDtoAsync(Expense e, CancellationToken ct)
    {
        var unitName = e.UnitId is { } u ? await db.Units.Where(x => x.Id == u).Select(x => x.Name).FirstOrDefaultAsync(ct) : null;
        var cycleName = e.CycleId is { } c ? await db.Cycles.Where(x => x.Id == c).Select(x => x.Name).FirstOrDefaultAsync(ct) : null;
        var attachments = await db.ExpenseAttachments.CountAsync(x => x.ExpenseId == e.Id, ct);
        return ToDto(e, unitName, cycleName, attachments);
    }

    private static ExpenseDto ToDto(Expense e, string? unitName, string? cycleName, int attachmentCount = 0) => new(
        e.Id, e.FarmId, e.Scope, e.Enterprise, e.UnitId, unitName, e.CycleId, cycleName,
        e.Category, e.Nature, e.Method, e.Amount, e.ExpenseDate, e.CoverageStart, e.CoverageEnd,
        e.Vendor, e.Note, e.AdjustsId, attachmentCount, e.OnCredit, e.AccountId);

    private static string Explain(Expense e)
    {
        var days = e.CoverageEnd.DayNumber - e.CoverageStart.DayNumber + 1;
        var target = e.Scope switch
        {
            ExpenseScope.Cycle => "the selected cycle",
            ExpenseScope.Unit => "cycles active in the selected unit",
            ExpenseScope.Enterprise => $"active {e.Enterprise} cycles",
            _ => "all active cycles on the farm"
        };
        var how = e.Scope == ExpenseScope.Cycle
            ? ""
            : e.Method switch
            {
                AllocationMethod.HeadCount => ", shared by head count",
                AllocationMethod.Area => ", shared by unit area",
                _ => ", shared equally"
            };
        return $"Split evenly over {days} day{(days == 1 ? "" : "s")} ({e.CoverageStart:d MMM} to {e.CoverageEnd:d MMM}), " +
               $"each day charged to {target}{how}. Days with no active cycle become idle overhead.";
    }
}
