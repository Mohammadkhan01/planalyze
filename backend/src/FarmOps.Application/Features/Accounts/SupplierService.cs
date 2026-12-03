using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using FarmOps.Application.Abstractions;
using FarmOps.Application.Common;
using FarmOps.Domain.Common;
using FarmOps.Domain.Entities;
using FarmOps.Domain.Enums;

namespace FarmOps.Application.Features.Accounts;

public sealed record SupplierBalanceDto(string Name, int Bills, decimal OnCredit, decimal Opening, decimal Paid, decimal Due, DateOnly LastDate);

public sealed record SupplierStatementLineDto(DateOnly Date, string Kind, string Description, decimal Owed, decimal Paid, decimal DueAfter);

public sealed record SupplierStatementDto(string Name, decimal Due, IReadOnlyList<SupplierStatementLineDto> Lines);

public sealed record SupplierPaymentRequest(
    Guid? Id,
    [Required] Guid FarmId,
    [Required, StringLength(120, MinimumLength = 1)] string Supplier,
    DateOnly Date,
    [Range(0.01, 1_000_000_000)] decimal Amount,
    /// <summary>The bank or wallet paid from. Leave empty for the cash box.</summary>
    Guid? AccountId,
    [StringLength(300)] string? Note);

public sealed record SupplierOpeningRequest(
    Guid? Id,
    [Required] Guid FarmId,
    [Required, StringLength(120, MinimumLength = 1)] string Supplier,
    DateOnly Date,
    [Range(0.01, 1_000_000_000)] decimal Amount,
    [StringLength(300)] string? Note);

public sealed record SupplierEntryDto(Guid Id, string Supplier, DateOnly Date, SupplierEntryKind Kind, decimal Amount, string? Note, string RecordedBy);

public interface ISupplierService
{
    Task<Result<IReadOnlyList<SupplierBalanceDto>>> BalancesAsync(Guid farmId, CancellationToken ct);
    Task<Result<SupplierStatementDto>> StatementAsync(Guid farmId, string supplier, CancellationToken ct);
    Task<Result<SupplierEntryDto>> PayAsync(SupplierPaymentRequest request, CancellationToken ct);
    Task<Result<SupplierEntryDto>> AddOpeningAsync(SupplierOpeningRequest request, CancellationToken ct);
}

/// <summary>
/// What is owed to each supplier. A purchase on credit keeps the unpaid part on the expense, and payments are separate rows,
/// so the bill and the payments are each recorded once and the balance can always be explained.
/// </summary>
public sealed class SupplierService(IAppDbContext db, ICurrentUser currentUser, IClock clock) : ISupplierService
{
    public async Task<Result<IReadOnlyList<SupplierBalanceDto>>> BalancesAsync(Guid farmId, CancellationToken ct)
    {
        if (!await db.Farms.AnyAsync(f => f.Id == farmId, ct)) return Errors.NotFound("Farm not found.");
        var (bills, entries) = await LoadAsync(farmId, null, ct);

        var names = bills.Select(b => b.Vendor!.Trim()).Concat(entries.Select(e => e.Supplier.Trim())).Distinct(StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<SupplierBalanceDto> rows = names.Select(name =>
        {
            var mine = bills.Where(b => Same(b.Vendor, name)).ToList();
            var theirs = entries.Where(e => Same(e.Supplier, name)).ToList();
            var credit = mine.Sum(b => b.OnCredit);
            var opening = theirs.Where(e => e.Kind == SupplierEntryKind.OpeningBalance).Sum(e => e.Amount);
            var paid = theirs.Where(e => e.Kind == SupplierEntryKind.Payment).Sum(e => e.Amount);
            var last = mine.Select(b => b.ExpenseDate).Concat(theirs.Select(e => e.EntryDate)).DefaultIfEmpty().Max();
            var display = mine.OrderByDescending(b => b.ExpenseDate).Select(b => b.Vendor!.Trim()).FirstOrDefault()
                          ?? theirs.OrderByDescending(e => e.EntryDate).Select(e => e.Supplier).First();
            return new SupplierBalanceDto(display, mine.Count, credit, opening, paid, credit + opening - paid, last);
        }).OrderByDescending(s => s.Due).ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();

        return Result<IReadOnlyList<SupplierBalanceDto>>.Success(rows);
    }

    public async Task<Result<SupplierStatementDto>> StatementAsync(Guid farmId, string supplier, CancellationToken ct)
    {
        if (!await db.Farms.AnyAsync(f => f.Id == farmId, ct)) return Errors.NotFound("Farm not found.");
        var (bills, entries) = await LoadAsync(farmId, supplier, ct);
        if (bills.Count == 0 && entries.Count == 0) return Errors.NotFound("No dealings with that supplier.");

        var events = bills.Select(b => (Date: b.ExpenseDate, At: b.CreatedAtUtc, Kind: "Bought on credit",
                Text: b.Note ?? b.Category, Owed: b.OnCredit, Paid: 0m))
            .Concat(entries.Select(e => (Date: e.EntryDate, At: e.CreatedAtUtc,
                Kind: e.Kind == SupplierEntryKind.Payment ? "Payment" : "Owed before the app",
                Text: e.Note ?? "", Owed: e.Kind == SupplierEntryKind.OpeningBalance ? e.Amount : 0m,
                Paid: e.Kind == SupplierEntryKind.Payment ? e.Amount : 0m)))
            .OrderBy(e => e.Date).ThenBy(e => e.At).ToList();

        decimal due = 0;
        var lines = new List<SupplierStatementLineDto>();
        foreach (var e in events)
        {
            due += e.Owed - e.Paid;
            lines.Add(new SupplierStatementLineDto(e.Date, e.Kind, e.Text, e.Owed, e.Paid, due));
        }
        var display = bills.OrderByDescending(b => b.ExpenseDate).Select(b => b.Vendor!.Trim()).FirstOrDefault() ?? entries[0].Supplier;
        return Result<SupplierStatementDto>.Success(new SupplierStatementDto(display, due, lines));
    }

    public async Task<Result<SupplierEntryDto>> PayAsync(SupplierPaymentRequest r, CancellationToken ct)
    {
        if (r.Id is { } id)
        {
            var existing = await db.SupplierEntries.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct);
            if (existing is not null) return Result<SupplierEntryDto>.Success(ToDto(existing));
            if (await db.ExistsInAnyTenantAsync<SupplierEntry>(id, ct)) return Errors.Conflict("This id is already in use.");
        }

        if (!await db.Farms.AnyAsync(f => f.Id == r.FarmId, ct)) return Errors.NotFound("Farm not found.");
        if (r.Date > clock.Today) return Errors.Validation("The date cannot be in the future.");
        if (r.AccountId is { } accountId && !await db.MoneyAccounts.AnyAsync(a => a.Id == accountId && a.FarmId == r.FarmId && a.IsActive, ct))
            return Errors.Validation("The account does not belong to this farm.");

        var statement = await StatementAsync(r.FarmId, r.Supplier, ct);
        if (!statement.IsSuccess) return Errors.NotFound("Nothing is owed to that supplier.");
        var due = statement.Value!.Due;
        if (r.Amount > due) return Errors.Rule($"Only {due:0.##} is owed to {statement.Value.Name}.");

        var entry = new SupplierEntry(currentUser.TenantId, r.Id, r.FarmId, statement.Value.Name, r.Date, SupplierEntryKind.Payment, r.Amount, r.AccountId, r.Note,
            currentUser.UserId, await UserNameAsync(ct));
        db.SupplierEntries.Add(entry);
        await db.SaveChangesAsync(ct);
        return Result<SupplierEntryDto>.Success(ToDto(entry));
    }

    public async Task<Result<SupplierEntryDto>> AddOpeningAsync(SupplierOpeningRequest r, CancellationToken ct)
    {
        if (r.Id is { } id)
        {
            var existing = await db.SupplierEntries.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct);
            if (existing is not null) return Result<SupplierEntryDto>.Success(ToDto(existing));
            if (await db.ExistsInAnyTenantAsync<SupplierEntry>(id, ct)) return Errors.Conflict("This id is already in use.");
        }

        if (!await db.Farms.AnyAsync(f => f.Id == r.FarmId, ct)) return Errors.NotFound("Farm not found.");
        if (r.Date > clock.Today) return Errors.Validation("The date cannot be in the future.");

        var known = await StatementAsync(r.FarmId, r.Supplier, ct);
        var name = known.IsSuccess ? known.Value!.Name : r.Supplier.Trim();
        var entry = new SupplierEntry(currentUser.TenantId, r.Id, r.FarmId, name, r.Date, SupplierEntryKind.OpeningBalance, r.Amount, null, r.Note,
            currentUser.UserId, await UserNameAsync(ct));
        db.SupplierEntries.Add(entry);
        await db.SaveChangesAsync(ct);
        return Result<SupplierEntryDto>.Success(ToDto(entry));
    }

    private async Task<(List<Expense> Bills, List<SupplierEntry> Entries)> LoadAsync(Guid farmId, string? supplier, CancellationToken ct)
    {
        var bills = await db.Expenses.AsNoTracking().Where(e => e.FarmId == farmId && e.OnCredit > 0 && e.Vendor != null).ToListAsync(ct);
        var entries = await db.SupplierEntries.AsNoTracking().Where(e => e.FarmId == farmId).ToListAsync(ct);
        if (supplier is not null)
        {
            bills = bills.Where(b => Same(b.Vendor, supplier)).ToList();
            entries = entries.Where(e => Same(e.Supplier, supplier)).ToList();
        }
        return (bills, entries);
    }

    private async Task<string> UserNameAsync(CancellationToken ct) =>
        await db.Users.AsNoTracking().Where(u => u.Id == currentUser.UserId).Select(u => u.DisplayName).FirstOrDefaultAsync(ct) ?? "";

    private static bool Same(string? a, string? b) => string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);

    private static SupplierEntryDto ToDto(SupplierEntry e) => new(e.Id, e.Supplier, e.EntryDate, e.Kind, e.Amount, e.Note, e.RecordedByName);
}
