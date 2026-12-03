using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using FarmOps.Application.Abstractions;
using FarmOps.Application.Common;
using FarmOps.Domain.Entities;

namespace FarmOps.Application.Features.Buyers;

public sealed record BuyerBalanceDto(
    string Name, int Deals, decimal TotalSold, decimal PaidAtSale, decimal PaidLater, decimal Due, DateOnly LastDealDate);

public sealed record StatementLineDto(DateOnly Date, string Kind, string Description, decimal Amount, decimal Paid, decimal DueAfter);

public sealed record BuyerStatementDto(string Name, decimal Due, IReadOnlyList<StatementLineDto> Lines);

public sealed record BuyerPaymentRequest(
    Guid? Id,
    [Required] Guid FarmId,
    [Required, StringLength(120, MinimumLength = 1)] string Buyer,
    DateOnly Date,
    [Range(0.01, 1_000_000_000)] decimal Amount,
    [StringLength(300)] string? Note,
    /// <summary>The bank or wallet the money went into. Leave empty for the cash box.</summary>
    Guid? AccountId = null);

public sealed record BuyerPaymentDto(Guid Id, string Buyer, DateOnly Date, decimal Amount, string? Note, string RecordedBy);

public sealed record MergeBuyersRequest(
    [Required] Guid FarmId,
    [Required, StringLength(120, MinimumLength = 1)] string From,
    [Required, StringLength(120, MinimumLength = 1)] string Into);

public sealed record DuplicateBuyersDto(IReadOnlyList<string> Names, string Suggested);

public interface IBuyerService
{
    Task<Result<IReadOnlyList<DuplicateBuyersDto>>> DuplicatesAsync(Guid farmId, CancellationToken ct);
    Task<Result<int>> MergeAsync(MergeBuyersRequest request, CancellationToken ct);
    Task<Result<IReadOnlyList<BuyerBalanceDto>>> BalancesAsync(Guid farmId, CancellationToken ct);
    Task<Result<BuyerStatementDto>> StatementAsync(Guid farmId, string buyer, CancellationToken ct);
    Task<Result<BuyerPaymentDto>> RecordPaymentAsync(BuyerPaymentRequest request, CancellationToken ct);
}

/// <summary>
/// What each buyer owes. Sales carry what was paid on the day; later payments are separate rows, so the history of
/// who handed over what, and when, is never overwritten.
/// </summary>
public sealed class BuyerService(IAppDbContext db, ICurrentUser currentUser, IClock clock) : IBuyerService
{
    public async Task<Result<IReadOnlyList<BuyerBalanceDto>>> BalancesAsync(Guid farmId, CancellationToken ct)
    {
        if (!await db.Farms.AnyAsync(f => f.Id == farmId, ct)) return Errors.NotFound("Farm not found.");
        var (sales, payments) = await LoadAsync(farmId, null, ct);

        var names = sales.Select(s => s.Buyer!).Concat(payments.Select(p => p.Buyer)).Distinct(StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<BuyerBalanceDto> rows = names.Select(name =>
        {
            var mine = sales.Where(s => Same(s.Buyer, name)).ToList();
            var paid = payments.Where(p => Same(p.Buyer, name)).ToList();
            var total = mine.Sum(s => s.Amount);
            var atSale = mine.Sum(s => s.PaidAmount);
            var later = paid.Sum(p => p.Amount);
            var last = mine.Select(s => s.SaleDate).Concat(paid.Select(p => p.PaymentDate)).DefaultIfEmpty().Max();
            var display = mine.OrderByDescending(s => s.SaleDate).Select(s => s.Buyer).FirstOrDefault() ?? name;
            return new BuyerBalanceDto(display!, mine.Count, total, atSale, later, total - atSale - later, last);
        }).OrderByDescending(b => b.Due).ThenBy(b => b.Name).ToList();

        return Result<IReadOnlyList<BuyerBalanceDto>>.Success(rows);
    }

    public async Task<Result<BuyerStatementDto>> StatementAsync(Guid farmId, string buyer, CancellationToken ct)
    {
        if (!await db.Farms.AnyAsync(f => f.Id == farmId, ct)) return Errors.NotFound("Farm not found.");
        var (sales, payments) = await LoadAsync(farmId, buyer, ct);
        if (sales.Count == 0 && payments.Count == 0) return Errors.NotFound("No dealings with that buyer.");

        var events = sales.Select(s => (Date: s.SaleDate, At: s.CreatedAtUtc, Kind: "Sale",
                Text: $"{s.Product} {s.Quantity:0.###} {s.QuantityUnit} × {s.Rate:0.##}", Amount: s.Amount, Paid: s.PaidAmount))
            .Concat(payments.Select(p => (Date: p.PaymentDate, At: p.CreatedAtUtc, Kind: "Payment",
                Text: p.Note ?? "", Amount: 0m, Paid: p.Amount)))
            .OrderBy(e => e.Date).ThenBy(e => e.At).ToList();

        decimal due = 0;
        var lines = new List<StatementLineDto>();
        foreach (var e in events)
        {
            due += e.Amount - e.Paid;
            lines.Add(new StatementLineDto(e.Date, e.Kind, e.Text, e.Amount, e.Paid, due));
        }
        var display = sales.OrderByDescending(s => s.SaleDate).Select(s => s.Buyer).FirstOrDefault() ?? buyer.Trim();
        return Result<BuyerStatementDto>.Success(new BuyerStatementDto(display!, due, lines));
    }

    public async Task<Result<BuyerPaymentDto>> RecordPaymentAsync(BuyerPaymentRequest r, CancellationToken ct)
    {
        if (r.Id is { } id)
        {
            var existing = await db.BuyerPayments.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);
            if (existing is not null) return Result<BuyerPaymentDto>.Success(ToDto(existing));
            if (await db.ExistsInAnyTenantAsync<BuyerPayment>(id, ct)) return Errors.Conflict("This id is already in use.");
        }

        if (!await db.Farms.AnyAsync(f => f.Id == r.FarmId, ct)) return Errors.NotFound("Farm not found.");
        if (r.Date > clock.Today) return Errors.Validation("The date cannot be in the future.");

        if (r.AccountId is { } accountId && !await db.MoneyAccounts.AnyAsync(a => a.Id == accountId && a.FarmId == r.FarmId && a.IsActive, ct))
            return Errors.Validation("The account does not belong to this farm.");

        var (sales, _) = await LoadAsync(r.FarmId, r.Buyer, ct);
        if (sales.Count == 0) return Errors.NotFound("No sales were recorded for that buyer.");
        var canonical = sales.OrderByDescending(s => s.SaleDate).Select(s => s.Buyer).First()!;

        var name = await db.Users.AsNoTracking().Where(u => u.Id == currentUser.UserId).Select(u => u.DisplayName).FirstOrDefaultAsync(ct) ?? "";
        var payment = new BuyerPayment(currentUser.TenantId, r.Id, r.FarmId, canonical, r.Date, r.Amount, r.Note, currentUser.UserId, name, r.AccountId);
        db.BuyerPayments.Add(payment);
        await db.SaveChangesAsync(ct);
        return Result<BuyerPaymentDto>.Success(ToDto(payment));
    }

    public async Task<Result<IReadOnlyList<DuplicateBuyersDto>>> DuplicatesAsync(Guid farmId, CancellationToken ct)
    {
        if (!await db.Farms.AnyAsync(f => f.Id == farmId, ct)) return Errors.NotFound("Farm not found.");
        var (sales, payments) = await LoadAsync(farmId, null, ct);
        var counts = sales.Select(s => s.Buyer!.Trim()).Concat(payments.Select(p => p.Buyer.Trim()))
            .GroupBy(n => n, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        var names = counts.Keys.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();

        var parent = names.ToDictionary(n => n, n => n, StringComparer.OrdinalIgnoreCase);
        string Find(string n) => parent[n] == n ? n : parent[n] = Find(parent[n]);
        for (var i = 0; i < names.Count; i++)
            for (var j = i + 1; j < names.Count; j++)
                if (BuyerNames.LookAlike(names[i], names[j])) parent[Find(names[i])] = Find(names[j]);

        var groups = names.GroupBy(Find, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1)
            .Select(g => new DuplicateBuyersDto(g.ToList(), g.OrderByDescending(n => counts[n]).ThenByDescending(n => n.Length).First()))
            .ToList();
        return Result<IReadOnlyList<DuplicateBuyersDto>>.Success(groups);
    }

    /// <summary>Renames every sale and payment of one spelling to another, so the balances become one.</summary>
    public async Task<Result<int>> MergeAsync(MergeBuyersRequest r, CancellationToken ct)
    {
        if (!await db.Farms.AnyAsync(f => f.Id == r.FarmId, ct)) return Errors.NotFound("Farm not found.");
        var into = r.Into.Trim();
        if (Same(r.From, into) && r.From.Trim() == into) return Errors.Validation("Choose two different names.");

        var cycleIds = await db.Cycles.Where(c => c.FarmId == r.FarmId).Select(c => c.Id).ToListAsync(ct);
        var sales = (await db.Sales.Where(s => s.Buyer != null && cycleIds.Contains(s.CycleId)).ToListAsync(ct)).Where(s => Same(s.Buyer, r.From)).ToList();
        var payments = (await db.BuyerPayments.Where(p => p.FarmId == r.FarmId).ToListAsync(ct)).Where(p => Same(p.Buyer, r.From)).ToList();
        if (sales.Count == 0 && payments.Count == 0) return Errors.NotFound("No dealings with that buyer.");

        foreach (var s in sales) s.ReassignBuyer(into);
        foreach (var p in payments) p.ReassignBuyer(into);
        await db.SaveChangesAsync(ct);
        return Result<int>.Success(sales.Count + payments.Count);
    }

    private async Task<(List<Sale> Sales, List<BuyerPayment> Payments)> LoadAsync(Guid farmId, string? buyer, CancellationToken ct)
    {
        var cycleIds = await db.Cycles.AsNoTracking().Where(c => c.FarmId == farmId).Select(c => c.Id).ToListAsync(ct);
        var sales = await db.Sales.AsNoTracking().Where(s => s.Buyer != null && cycleIds.Contains(s.CycleId)).ToListAsync(ct);
        var payments = await db.BuyerPayments.AsNoTracking().Where(p => p.FarmId == farmId).ToListAsync(ct);
        if (buyer is not null)
        {
            sales = sales.Where(s => Same(s.Buyer, buyer)).ToList();
            payments = payments.Where(p => Same(p.Buyer, buyer)).ToList();
        }
        return (sales, payments);
    }

    private static bool Same(string? a, string? b) =>
        string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);

    private static BuyerPaymentDto ToDto(BuyerPayment p) => new(p.Id, p.Buyer, p.PaymentDate, p.Amount, p.Note, p.RecordedByName);
}

/// <summary>Decides when two typed names are probably the same person ("Rahim", "rahim bepary", "Rahimm").</summary>
public static class BuyerNames
{
    private static readonly string[] Titles = ["bepary", "beparee", "bepari", "vai", "bhai", "mia", "miah", "sir", "haji", "md"];

    public static string Key(string name)
    {
        var words = name.ToLowerInvariant().Split([' ', '.', ',', '-', '_'], StringSplitOptions.RemoveEmptyEntries)
            .Where(w => !Titles.Contains(w));
        return string.Concat(words);
    }

    public static bool LookAlike(string a, string b)
    {
        var x = Key(a);
        var y = Key(b);
        if (x.Length == 0 || y.Length == 0) return false;
        if (x == y) return true;
        if (Math.Min(x.Length, y.Length) >= 4 && (x.StartsWith(y, StringComparison.Ordinal) || y.StartsWith(x, StringComparison.Ordinal))) return true;
        return Math.Min(x.Length, y.Length) >= 5 && Distance(x, y) <= 1;
    }

    private static int Distance(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (var j = 0; j <= b.Length; j++) d[0, j] = j;
        for (var i = 1; i <= a.Length; i++)
            for (var j = 1; j <= b.Length; j++)
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
        return d[a.Length, b.Length];
    }
}
