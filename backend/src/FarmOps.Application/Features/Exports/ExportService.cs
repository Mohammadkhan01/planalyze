using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using FarmOps.Application.Abstractions;
using FarmOps.Application.Common;
using FarmOps.Application.Features.Buyers;
using FarmOps.Domain.Enums;

namespace FarmOps.Application.Features.Exports;

public sealed record CsvFile(string FileName, byte[] Content);

public interface IExportService
{
    Task<Result<CsvFile>> ExpensesAsync(Guid farmId, DateOnly? from, DateOnly? to, CancellationToken ct);
    Task<Result<CsvFile>> SalesAsync(Guid farmId, DateOnly? from, DateOnly? to, CancellationToken ct);
    Task<Result<CsvFile>> CollectionsAsync(Guid farmId, DateOnly? from, DateOnly? to, CancellationToken ct);
    Task<Result<CsvFile>> BuyersAsync(Guid farmId, CancellationToken ct);
    Task<Result<CsvFile>> BuyerStatementAsync(Guid farmId, string buyer, CancellationToken ct);
    Task<Result<CsvFile>> StockAsync(Guid farmId, CancellationToken ct);
    Task<Result<CsvFile>> WagesAsync(Guid farmId, CancellationToken ct);
}

/// <summary>
/// Spreadsheet-ready CSV. A byte-order mark makes Excel read Bangla correctly, and cells that start with = + - @ are
/// prefixed so a name typed as a formula cannot run when someone opens the file.
/// </summary>
public sealed class ExportService(IAppDbContext db, IBuyerService buyers, IClock clock) : IExportService
{
    private const int MaxRows = 50_000;

    public async Task<Result<CsvFile>> ExpensesAsync(Guid farmId, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        if (!await FarmExistsAsync(farmId, ct)) return Errors.NotFound("Farm not found.");
        var q = db.Expenses.AsNoTracking().Where(e => e.FarmId == farmId);
        if (from is { } f) q = q.Where(e => e.ExpenseDate >= f);
        if (to is { } t) q = q.Where(e => e.ExpenseDate <= t);
        var rows = await q.OrderBy(e => e.ExpenseDate).ThenBy(e => e.CreatedAtUtc).Take(MaxRows).ToListAsync(ct);

        var unitNames = await db.Units.AsNoTracking().Where(u => u.FarmId == farmId).ToDictionaryAsync(u => u.Id, u => u.Name, ct);
        var cycleNames = await db.Cycles.AsNoTracking().Where(c => c.FarmId == farmId).ToDictionaryAsync(c => c.Id, c => c.Name, ct);

        return Build("expenses", [
            "Date", "Category", "Applies to", "Target", "Nature", "Amount", "Paid to", "Note", "From", "To", "Is adjustment"],
            rows.Select(e => new[]
            {
                Date(e.ExpenseDate), e.Category, e.Scope.ToString(),
                e.Scope switch
                {
                    ExpenseScope.Cycle => cycleNames.GetValueOrDefault(e.CycleId ?? Guid.Empty) ?? "",
                    ExpenseScope.Unit => unitNames.GetValueOrDefault(e.UnitId ?? Guid.Empty) ?? "",
                    ExpenseScope.Enterprise => e.Enterprise?.ToString() ?? "",
                    _ => "Whole farm"
                },
                e.Nature.ToString(), Money(e.Amount), e.Vendor ?? "", e.Note ?? "", Date(e.CoverageStart), Date(e.CoverageEnd), e.AdjustsId is null ? "No" : "Yes"
            }));
    }

    public async Task<Result<CsvFile>> SalesAsync(Guid farmId, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        if (!await FarmExistsAsync(farmId, ct)) return Errors.NotFound("Farm not found.");
        var cycles = await db.Cycles.AsNoTracking().Where(c => c.FarmId == farmId).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var ids = cycles.Keys.ToList();
        var q = db.Sales.AsNoTracking().Where(s => ids.Contains(s.CycleId));
        if (from is { } f) q = q.Where(s => s.SaleDate >= f);
        if (to is { } t) q = q.Where(s => s.SaleDate <= t);
        var rows = await q.OrderBy(s => s.SaleDate).ThenBy(s => s.CreatedAtUtc).Take(MaxRows).ToListAsync(ct);

        return Build("sales", ["Date", "Cycle", "Product", "Quantity", "Unit", "Rate", "Amount", "Buyer", "Paid", "Due"],
            rows.Select(s => new[]
            {
                Date(s.SaleDate), cycles.GetValueOrDefault(s.CycleId) ?? "", s.Product, Num(s.Quantity), s.QuantityUnit,
                Money(s.Rate), Money(s.Amount), s.Buyer ?? "", Money(s.PaidAmount), Money(s.Due)
            }));
    }

    public async Task<Result<CsvFile>> CollectionsAsync(Guid farmId, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        if (!await FarmExistsAsync(farmId, ct)) return Errors.NotFound("Farm not found.");
        var q = db.Collections.AsNoTracking().Where(c => c.FarmId == farmId);
        if (from is { } f) q = q.Where(c => c.EntryDate >= f);
        if (to is { } t) q = q.Where(c => c.EntryDate <= t);
        var rows = await q.OrderBy(c => c.EntryDate).ThenBy(c => c.CreatedAtUtc).Take(MaxRows).ToListAsync(ct);

        var saleIds = rows.Where(r => r.SaleId != null).Select(r => r.SaleId!.Value).ToList();
        var sales = await db.Sales.AsNoTracking().Where(s => saleIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, ct);
        var cycles = await db.Cycles.AsNoTracking().Where(c => c.FarmId == farmId).ToDictionaryAsync(c => c.Id, c => c.Name, ct);

        return Build("collections", ["Date", "Item", "Quantity", "Unit", "Cycle", "Recorded by", "Buyer", "Rate", "Amount", "Received", "Due", "Note"],
            rows.Select(c =>
            {
                var sale = c.SaleId is { } id ? sales.GetValueOrDefault(id) : null;
                return new[]
                {
                    Date(c.EntryDate), c.Product, Num(c.Quantity), c.Unit, c.CycleId is { } cy ? cycles.GetValueOrDefault(cy) ?? "" : "", c.RecordedByName,
                    sale?.Buyer ?? "", sale is null ? "" : Money(sale.Rate), sale is null ? "" : Money(sale.Amount),
                    sale is null ? "" : Money(sale.PaidAmount), sale is null ? "" : Money(sale.Due), c.Note ?? ""
                };
            }));
    }

    public async Task<Result<CsvFile>> BuyersAsync(Guid farmId, CancellationToken ct)
    {
        var result = await buyers.BalancesAsync(farmId, ct);
        if (!result.IsSuccess) return result.Error!;
        return Build("buyer-balances", ["Buyer", "Deals", "Total sold", "Paid at sale", "Paid later", "Still due", "Last deal"],
            result.Value!.Select(b => new[] { b.Name, b.Deals.ToString(CultureInfo.InvariantCulture), Money(b.TotalSold), Money(b.PaidAtSale), Money(b.PaidLater), Money(b.Due), Date(b.LastDealDate) }));
    }

    public async Task<Result<CsvFile>> BuyerStatementAsync(Guid farmId, string buyer, CancellationToken ct)
    {
        var result = await buyers.StatementAsync(farmId, buyer, ct);
        if (!result.IsSuccess) return result.Error!;
        return Build($"statement-{result.Value!.Name}", ["Date", "Type", "Details", "Amount", "Paid", "Due after"],
            result.Value.Lines.Select(l => new[] { Date(l.Date), l.Kind, l.Description, Money(l.Amount), Money(l.Paid), Money(l.DueAfter) }));
    }

    public async Task<Result<CsvFile>> StockAsync(Guid farmId, CancellationToken ct)
    {
        if (!await FarmExistsAsync(farmId, ct)) return Errors.NotFound("Farm not found.");
        var items = await db.InventoryItems.AsNoTracking().Where(i => i.FarmId == farmId && i.IsActive).OrderBy(i => i.Category).ThenBy(i => i.Name).ToListAsync(ct);
        var ids = items.Select(i => i.Id).ToList();
        var moves = await db.StockMovements.AsNoTracking().Where(m => ids.Contains(m.ItemId)).ToListAsync(ct);
        return Build("stock", ["Item", "Category", "Unit", "In stock", "Reorder at", "Low"],
            items.Select(i =>
            {
                var balance = moves.Where(m => m.ItemId == i.Id).Sum(m => m.Delta);
                return new[] { i.Name, i.Category.ToString(), i.Unit, Num(balance), Num(i.ReorderLevel), i.ReorderLevel > 0 && balance <= i.ReorderLevel ? "Yes" : "No" };
            }));
    }

    public async Task<Result<CsvFile>> WagesAsync(Guid farmId, CancellationToken ct)
    {
        if (!await FarmExistsAsync(farmId, ct)) return Errors.NotFound("Farm not found.");
        var employees = await db.Employees.AsNoTracking().Where(e => e.FarmId == farmId && e.IsActive).OrderBy(e => e.Name).ToListAsync(ct);
        var ids = employees.Select(e => e.Id).ToList();
        var attendance = await db.Attendance.AsNoTracking().Where(a => ids.Contains(a.EmployeeId)).ToListAsync(ct);
        var payments = await db.WagePayments.AsNoTracking().Where(p => ids.Contains(p.EmployeeId)).ToListAsync(ct);
        var monthStart = new DateOnly(clock.Today.Year, clock.Today.Month, 1);

        return Build("wages", ["Name", "Daily wage", "Days this month", "Earned this month", "Paid this month", "Balance owed"],
            employees.Select(e =>
            {
                var mine = attendance.Where(a => a.EmployeeId == e.Id).ToList();
                var paid = payments.Where(p => p.EmployeeId == e.Id).ToList();
                var month = mine.Where(a => a.Date >= monthStart).ToList();
                return new[]
                {
                    e.Name, Money(e.DailyWage), Num(month.Sum(a => Domain.Entities.AttendanceRecord.Factor(a.Status))), Money(month.Sum(a => a.Earned)),
                    Money(paid.Where(p => p.PaymentDate >= monthStart).Sum(p => p.Amount)), Money(mine.Sum(a => a.Earned) - paid.Sum(p => p.Amount))
                };
            }));
    }

    private Task<bool> FarmExistsAsync(Guid farmId, CancellationToken ct) => db.Farms.AnyAsync(f => f.Id == farmId, ct);

    private Result<CsvFile> Build(string name, string[] header, IEnumerable<string[]> rows)
    {
        var sb = new StringBuilder();
        sb.Append(string.Join(',', header.Select(Cell))).Append("\r\n");
        foreach (var row in rows) sb.Append(string.Join(',', row.Select(Cell))).Append("\r\n");

        var safeName = new string(name.Where(c => char.IsLetterOrDigit(c) || c is '-' or '_').ToArray());
        if (safeName.Length == 0) safeName = "export";
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return Result<CsvFile>.Success(new CsvFile($"farmops-{safeName}-{clock.Today:yyyy-MM-dd}.csv", bytes));
    }

    public static string Cell(string value)
    {
        if (value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r' && !IsPlainNumber(value)) value = "'" + value;
        return value.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }

    private static bool IsPlainNumber(string v) =>
        decimal.TryParse(v, NumberStyles.Number | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _);

    private static string Date(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static string Money(decimal v) => v.ToString("0.00", CultureInfo.InvariantCulture);
    private static string Num(decimal v) => v.ToString("0.###", CultureInfo.InvariantCulture);
}
