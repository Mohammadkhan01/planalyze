using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using FarmOps.Application.Abstractions;
using FarmOps.Application.Common;
using FarmOps.Domain.Common;
using FarmOps.Domain.Entities;
using FarmOps.Domain.Enums;

namespace FarmOps.Application.Features.Accounts;

public sealed record AccountDto(Guid Id, string Name, MoneyAccountKind Kind, decimal OpeningBalance, DateOnly OpeningDate, bool IsDefault, decimal Balance);

public sealed record CreateAccountRequest(
    Guid? Id,
    [Required] Guid FarmId,
    [Required, StringLength(80, MinimumLength = 1)] string Name,
    [EnumDataType(typeof(MoneyAccountKind))] MoneyAccountKind Kind,
    [Range(-1_000_000_000, 1_000_000_000)] decimal OpeningBalance,
    DateOnly OpeningDate);

public sealed record UpdateAccountRequest(
    [Required, StringLength(80, MinimumLength = 1)] string Name,
    [Range(-1_000_000_000, 1_000_000_000)] decimal OpeningBalance,
    DateOnly OpeningDate);

public sealed record AccountEntryRequest(
    Guid? Id,
    [Required] Guid FarmId,
    [Required] Guid AccountId,
    Guid? ToAccountId,
    DateOnly Date,
    [EnumDataType(typeof(AccountEntryKind))] AccountEntryKind Kind,
    [Range(0.01, 1_000_000_000)] decimal Amount,
    [StringLength(300)] string? Note);

/// <summary>Kind is a fixed phrase the app words in the reader's language; Description is the person, bill or note.</summary>
public sealed record CashLineDto(
    DateOnly Date, string Kind, string Description, Guid AccountId, string AccountName, decimal MoneyIn, decimal MoneyOut, decimal Balance, Guid? EntryId, bool CanDelete);

public sealed record CashBookDto(
    Guid FarmId, DateOnly From, DateOnly To, decimal OpeningBalance, decimal TotalIn, decimal TotalOut, decimal ClosingBalance,
    IReadOnlyList<AccountDto> Accounts, IReadOnlyList<CashLineDto> Lines);

public interface ICashBookService
{
    Task<Result<IReadOnlyList<AccountDto>>> AccountsAsync(Guid farmId, CancellationToken ct);
    Task<Result<AccountDto>> CreateAccountAsync(CreateAccountRequest request, CancellationToken ct);
    Task<Result<AccountDto>> UpdateAccountAsync(Guid id, UpdateAccountRequest request, CancellationToken ct);
    Task<Result> RetireAccountAsync(Guid id, CancellationToken ct);
    Task<Result<CashBookDto>> BookAsync(Guid farmId, Guid? accountId, DateOnly? from, DateOnly? to, CancellationToken ct);
    Task<Result> AddEntryAsync(AccountEntryRequest request, CancellationToken ct);
    Task<Result> DeleteEntryAsync(Guid id, CancellationToken ct);
}

/// <summary>
/// Where the farm's money is. Sales paid on the day, buyer and supplier payments, expenses and wages appear here by
/// themselves, and anything with no account named counts as cash. The balance is always the opening balance plus the
/// lines, so it can be explained and can never disagree with the rest of the app.
/// </summary>
public sealed class CashBookService(IAppDbContext db, ICurrentUser currentUser, IClock clock) : ICashBookService
{
    private const int MaxWindowDays = 731;
    private const string DefaultName = "Cash in hand";

    private sealed record Event(DateOnly Date, DateTime At, string Kind, string Description, Guid AccountId, decimal In, decimal Out, Guid? EntryId = null);

    public async Task<Result<IReadOnlyList<AccountDto>>> AccountsAsync(Guid farmId, CancellationToken ct)
    {
        if (!await db.Farms.AnyAsync(f => f.Id == farmId, ct)) return Errors.NotFound("Farm not found.");
        var accounts = await EnsureAccountsAsync(farmId, ct);
        var events = await GatherAsync(farmId, accounts, ct);
        return Result<IReadOnlyList<AccountDto>>.Success(ToDtos(accounts, events));
    }

    public async Task<Result<AccountDto>> CreateAccountAsync(CreateAccountRequest r, CancellationToken ct)
    {
        if (r.Id is { } id)
        {
            var existing = await db.MoneyAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, ct);
            if (existing is not null) return Result<AccountDto>.Success(ToDtos([existing], [])[0]);
            if (await db.ExistsInAnyTenantAsync<MoneyAccount>(id, ct)) return Errors.Conflict("This id is already in use.");
        }
        if (!await db.Farms.AnyAsync(f => f.Id == r.FarmId, ct)) return Errors.NotFound("Farm not found.");
        if (r.OpeningDate > clock.Today) return Errors.Validation("The opening date cannot be in the future.");
        await EnsureAccountsAsync(r.FarmId, ct);
        if ((await db.MoneyAccounts.Where(a => a.FarmId == r.FarmId && a.IsActive).Select(a => a.Name).ToListAsync(ct))
            .Any(n => string.Equals(n, r.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
            return Errors.Conflict("An account with this name already exists.");

        MoneyAccount account;
        try
        {
            account = new MoneyAccount(currentUser.TenantId, r.Id, r.FarmId, r.Name, r.Kind, r.OpeningBalance, r.OpeningDate);
        }
        catch (DomainException ex)
        {
            return Errors.Validation(ex.Message);
        }
        db.MoneyAccounts.Add(account);
        await db.SaveChangesAsync(ct);
        return Result<AccountDto>.Success(ToDtos([account], await GatherAsync(r.FarmId, [account], ct))[0]);
    }

    public async Task<Result<AccountDto>> UpdateAccountAsync(Guid id, UpdateAccountRequest r, CancellationToken ct)
    {
        var account = await db.MoneyAccounts.FirstOrDefaultAsync(a => a.Id == id && a.IsActive, ct);
        if (account is null) return Errors.NotFound("Account not found.");
        if (r.OpeningDate > clock.Today) return Errors.Validation("The opening date cannot be in the future.");
        try
        {
            account.Update(r.Name, r.OpeningBalance, r.OpeningDate);
        }
        catch (DomainException ex)
        {
            return Errors.Validation(ex.Message);
        }
        await db.SaveChangesAsync(ct);
        return Result<AccountDto>.Success(ToDtos([account], await GatherAsync(account.FarmId, [account], ct))[0]);
    }

    public async Task<Result> RetireAccountAsync(Guid id, CancellationToken ct)
    {
        var account = await db.MoneyAccounts.FirstOrDefaultAsync(a => a.Id == id && a.IsActive, ct);
        if (account is null) return Result.Failure(Errors.NotFound("Account not found."));
        if (account.IsDefault) return Result.Failure(Errors.Rule("The cash account cannot be removed."));

        var all = await db.MoneyAccounts.AsNoTracking().Where(a => a.FarmId == account.FarmId).ToListAsync(ct);
        var balance = ToDtos([account], await GatherAsync(account.FarmId, all, ct))[0].Balance;
        if (balance != 0) return Result.Failure(Errors.Rule($"Move the {balance:0.##} out of this account before removing it."));
        account.Retire();
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result<CashBookDto>> BookAsync(Guid farmId, Guid? accountId, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        if (!await db.Farms.AnyAsync(f => f.Id == farmId, ct)) return Errors.NotFound("Farm not found.");
        var today = clock.Today;
        var end = to ?? today;
        var start = from ?? end.AddDays(-29);
        if (end < start) return Errors.Validation("'to' cannot be before 'from'.");
        if (end.DayNumber - start.DayNumber + 1 > MaxWindowDays) return Errors.Validation($"The window can span at most {MaxWindowDays} days.");

        var accounts = await EnsureAccountsAsync(farmId, ct);
        var events = await GatherAsync(farmId, accounts, ct);
        var dtos = ToDtos(accounts, events);
        var names = accounts.ToDictionary(a => a.Id, a => a.Name);

        if (accountId is { } only)
        {
            if (!accounts.Any(a => a.Id == only)) return Errors.NotFound("Account not found.");
            events = events.Where(e => e.AccountId == only).ToList();
        }

        var ordered = events.OrderBy(e => e.Date).ThenBy(e => e.At).ToList();
        var before = ordered.Where(e => e.Date < start).Sum(e => e.In - e.Out);
        var running = before;
        var lines = new List<CashLineDto>();
        var weekAgo = today.AddDays(-7);
        foreach (var e in ordered.Where(e => e.Date >= start && e.Date <= end))
        {
            running += e.In - e.Out;
            lines.Add(new CashLineDto(e.Date, e.Kind, e.Description, e.AccountId, names.GetValueOrDefault(e.AccountId) ?? "", e.In, e.Out, running,
                e.EntryId, e.EntryId is not null && e.Date >= weekAgo));
        }

        return Result<CashBookDto>.Success(new CashBookDto(
            farmId, start, end, before, lines.Sum(l => l.MoneyIn), lines.Sum(l => l.MoneyOut), running, dtos, lines));
    }

    public async Task<Result> AddEntryAsync(AccountEntryRequest r, CancellationToken ct)
    {
        if (r.Id is { } id)
        {
            if (await db.AccountEntries.AnyAsync(e => e.Id == id, ct)) return Result.Success();
            if (await db.ExistsInAnyTenantAsync<AccountEntry>(id, ct)) return Result.Failure(Errors.Conflict("This id is already in use."));
        }
        if (!await db.Farms.AnyAsync(f => f.Id == r.FarmId, ct)) return Result.Failure(Errors.NotFound("Farm not found."));
        if (r.Date > clock.Today) return Result.Failure(Errors.Validation("The date cannot be in the future."));

        var accounts = await db.MoneyAccounts.AsNoTracking().Where(a => a.FarmId == r.FarmId && a.IsActive).ToListAsync(ct);
        var from = accounts.FirstOrDefault(a => a.Id == r.AccountId);
        if (from is null) return Result.Failure(Errors.NotFound("Account not found."));
        var to = r.ToAccountId is { } t ? accounts.FirstOrDefault(a => a.Id == t) : null;
        if (r.ToAccountId is not null && to is null) return Result.Failure(Errors.NotFound("The other account was not found."));
        if (r.Date < from.OpeningDate || (to is not null && r.Date < to.OpeningDate))
            return Result.Failure(Errors.Rule("The date is before the account's opening date."));

        try
        {
            db.AccountEntries.Add(new AccountEntry(currentUser.TenantId, r.Id, r.FarmId, r.AccountId, r.ToAccountId, r.Date, r.Kind, r.Amount, r.Note,
                currentUser.UserId, await UserNameAsync(ct)));
        }
        catch (DomainException ex)
        {
            return Result.Failure(Errors.Validation(ex.Message));
        }
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result> DeleteEntryAsync(Guid id, CancellationToken ct)
    {
        var entry = await db.AccountEntries.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (entry is null) return Result.Failure(Errors.NotFound("Entry not found."));
        if (entry.EntryDate < clock.Today.AddDays(-7)) return Result.Failure(Errors.Rule("Only entries from the last 7 days can be deleted."));
        db.AccountEntries.Remove(entry);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    /// <summary>The cash box exists from the first time the cash book is opened, so there is always somewhere for money to go.</summary>
    private async Task<List<MoneyAccount>> EnsureAccountsAsync(Guid farmId, CancellationToken ct)
    {
        var accounts = await db.MoneyAccounts.AsNoTracking().Where(a => a.FarmId == farmId).ToListAsync(ct);
        if (accounts.Any(a => a.IsDefault)) return accounts;

        var cash = new MoneyAccount(currentUser.TenantId, null, farmId, DefaultName, MoneyAccountKind.Cash, 0m, await EarliestRecordAsync(farmId, ct), isDefault: true);
        db.MoneyAccounts.Add(cash);
        try
        {
            await db.SaveChangesAsync(ct);
            accounts.Add(cash);
        }
        catch (DbUpdateException)
        {
            db.Detach(cash);
            accounts = await db.MoneyAccounts.AsNoTracking().Where(a => a.FarmId == farmId).ToListAsync(ct);
        }
        return accounts;
    }

    /// <summary>The cash box starts at the oldest money record the farm already has, so history is not hidden the first time the book is opened.</summary>
    private async Task<DateOnly> EarliestRecordAsync(Guid farmId, CancellationToken ct)
    {
        var dates = new List<DateOnly> { clock.Today };
        var cycleIds = await db.Cycles.AsNoTracking().Where(c => c.FarmId == farmId).Select(c => c.Id).ToListAsync(ct);
        if (await db.Sales.AnyAsync(s => cycleIds.Contains(s.CycleId), ct))
            dates.Add(await db.Sales.Where(s => cycleIds.Contains(s.CycleId)).MinAsync(s => s.SaleDate, ct));
        if (await db.Expenses.AnyAsync(e => e.FarmId == farmId, ct))
            dates.Add(await db.Expenses.Where(e => e.FarmId == farmId).MinAsync(e => e.ExpenseDate, ct));
        if (await db.BuyerPayments.AnyAsync(p => p.FarmId == farmId, ct))
            dates.Add(await db.BuyerPayments.Where(p => p.FarmId == farmId).MinAsync(p => p.PaymentDate, ct));
        if (await db.SupplierEntries.AnyAsync(p => p.FarmId == farmId, ct))
            dates.Add(await db.SupplierEntries.Where(p => p.FarmId == farmId).MinAsync(p => p.EntryDate, ct));
        return dates.Min();
    }

    private async Task<List<Event>> GatherAsync(Guid farmId, IReadOnlyList<MoneyAccount> accounts, CancellationToken ct)
    {
        var all = await db.MoneyAccounts.AsNoTracking().Where(a => a.FarmId == farmId).ToListAsync(ct);
        var known = all.Concat(accounts.Where(a => all.All(x => x.Id != a.Id))).ToList();
        var cashId = known.FirstOrDefault(a => a.IsDefault)?.Id ?? Guid.Empty;
        var wanted = accounts.Select(a => a.Id).ToHashSet();
        var opening = known.ToDictionary(a => a.Id, a => a.OpeningDate);
        var events = new List<Event>();

        foreach (var a in accounts)
            if (a.OpeningBalance != 0)
                events.Add(new Event(a.OpeningDate, a.CreatedAtUtc, "Opening balance", "", a.Id, Math.Max(a.OpeningBalance, 0), Math.Max(-a.OpeningBalance, 0)));

        var cycleIds = await db.Cycles.AsNoTracking().Where(c => c.FarmId == farmId).Select(c => c.Id).ToListAsync(ct);
        foreach (var s in await db.Sales.AsNoTracking().Where(s => cycleIds.Contains(s.CycleId) && s.PaidAmount > 0).ToListAsync(ct))
            events.Add(new Event(s.SaleDate, s.CreatedAtUtc, "Sale", $"{s.Product} - {s.Buyer ?? ""}".TrimEnd(' ', '-'), cashId, s.PaidAmount, 0));

        foreach (var p in await db.BuyerPayments.AsNoTracking().Where(p => p.FarmId == farmId).ToListAsync(ct))
            events.Add(new Event(p.PaymentDate, p.CreatedAtUtc, "Buyer payment", p.Buyer, p.AccountId ?? cashId, p.Amount, 0));

        foreach (var e in await db.Expenses.AsNoTracking().Where(e => e.FarmId == farmId).ToListAsync(ct))
        {
            var paid = e.Amount - e.OnCredit;
            if (paid == 0) continue;
            var text = string.IsNullOrWhiteSpace(e.Vendor) ? e.Category : $"{e.Category} - {e.Vendor}";
            events.Add(paid > 0
                ? new Event(e.ExpenseDate, e.CreatedAtUtc, "Expense", text, e.AccountId ?? cashId, 0, paid)
                : new Event(e.ExpenseDate, e.CreatedAtUtc, "Expense correction", text, e.AccountId ?? cashId, -paid, 0));
        }

        foreach (var p in await db.SupplierEntries.AsNoTracking().Where(p => p.FarmId == farmId && p.Kind == SupplierEntryKind.Payment).ToListAsync(ct))
            events.Add(new Event(p.EntryDate, p.CreatedAtUtc, "Supplier payment", p.Supplier, p.AccountId ?? cashId, 0, p.Amount));

        var employeeIds = await db.Employees.AsNoTracking().Where(e => e.FarmId == farmId).Select(e => e.Id).ToListAsync(ct);
        var employees = await db.Employees.AsNoTracking().Where(e => e.FarmId == farmId).ToDictionaryAsync(e => e.Id, e => e.Name, ct);
        foreach (var w in await db.WagePayments.AsNoTracking().Where(w => employeeIds.Contains(w.EmployeeId) && w.ExpenseId == null).ToListAsync(ct))
            events.Add(new Event(w.PaymentDate, w.CreatedAtUtc, "Wages", employees.GetValueOrDefault(w.EmployeeId) ?? "", cashId, 0, w.Amount));

        foreach (var m in await db.AccountEntries.AsNoTracking().Where(m => m.FarmId == farmId).ToListAsync(ct))
        {
            var note = m.Note ?? "";
            switch (m.Kind)
            {
                case AccountEntryKind.OwnerIn or AccountEntryKind.OtherIn:
                    events.Add(new Event(m.EntryDate, m.CreatedAtUtc, m.Kind == AccountEntryKind.OwnerIn ? "Owner put in" : "Other money in", note, m.AccountId, m.Amount, 0, m.Id));
                    break;
                case AccountEntryKind.OwnerOut or AccountEntryKind.OtherOut:
                    events.Add(new Event(m.EntryDate, m.CreatedAtUtc, m.Kind == AccountEntryKind.OwnerOut ? "Owner took out" : "Other money out", note, m.AccountId, 0, m.Amount, m.Id));
                    break;
                default:
                    events.Add(new Event(m.EntryDate, m.CreatedAtUtc, "Transfer out", note, m.AccountId, 0, m.Amount, m.Id));
                    if (m.ToAccountId is { } to) events.Add(new Event(m.EntryDate, m.CreatedAtUtc, "Transfer in", note, to, m.Amount, 0, m.Id));
                    break;
            }
        }

        return events
            .Where(e => wanted.Contains(e.AccountId) && opening.TryGetValue(e.AccountId, out var from) && e.Date >= from)
            .ToList();
    }

    private List<AccountDto> ToDtos(IReadOnlyList<MoneyAccount> accounts, IReadOnlyList<Event> events)
    {
        var today = clock.Today;
        return accounts.Where(a => a.IsActive)
            .OrderByDescending(a => a.IsDefault).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .Select(a => new AccountDto(a.Id, a.Name, a.Kind, a.OpeningBalance, a.OpeningDate, a.IsDefault,
                events.Where(e => e.AccountId == a.Id && e.Date <= today).Sum(e => e.In - e.Out)))
            .ToList();
    }

    private async Task<string> UserNameAsync(CancellationToken ct) =>
        await db.Users.AsNoTracking().Where(u => u.Id == currentUser.UserId).Select(u => u.DisplayName).FirstOrDefaultAsync(ct) ?? "";
}
