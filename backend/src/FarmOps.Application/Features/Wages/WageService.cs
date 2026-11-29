using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using FarmOps.Application.Abstractions;
using FarmOps.Application.Common;
using FarmOps.Domain.Common;
using FarmOps.Domain.Entities;
using FarmOps.Domain.Enums;

namespace FarmOps.Application.Features.Wages;

public sealed record EmployeeRequest(
    Guid? Id,
    [Required] Guid FarmId,
    [Required, StringLength(100, MinimumLength = 1)] string Name,
    [StringLength(30)] string? Phone,
    [Range(0, 10_000_000)] decimal DailyWage);

public sealed record EmployeeUpdateRequest(
    [Required, StringLength(100, MinimumLength = 1)] string Name,
    [StringLength(30)] string? Phone,
    [Range(0, 10_000_000)] decimal DailyWage);

public sealed record EmployeeDto(
    Guid Id, Guid FarmId, string Name, string? Phone, decimal DailyWage,
    decimal DaysThisMonth, decimal EarnedThisMonth, decimal PaidThisMonth, decimal Balance);

public sealed record AttendanceRowDto(Guid EmployeeId, string Name, decimal DailyWage, AttendanceStatus? Status);

public sealed record SetAttendanceRequest(
    [Required] Guid EmployeeId, DateOnly Date, [EnumDataType(typeof(AttendanceStatus))] AttendanceStatus Status);

public sealed record WagePaymentRequest(
    Guid? Id,
    [Required] Guid EmployeeId,
    DateOnly Date,
    [Range(0.01, 1_000_000_000)] decimal Amount,
    [EnumDataType(typeof(WagePaymentKind))] WagePaymentKind Kind,
    [StringLength(300)] string? Note,
    bool RecordAsExpense = true);

public sealed record WagePaymentDto(Guid Id, Guid EmployeeId, string EmployeeName, DateOnly Date, decimal Amount, WagePaymentKind Kind, string? Note, bool BookedAsExpense);

public sealed record WageStatementLineDto(DateOnly Date, string Kind, string Description, decimal Earned, decimal Paid, decimal BalanceAfter);

public sealed record WageStatementDto(Guid EmployeeId, string Name, decimal Balance, IReadOnlyList<WageStatementLineDto> Lines);

public interface IWageService
{
    Task<Result<IReadOnlyList<EmployeeDto>>> ListAsync(Guid farmId, CancellationToken ct);
    Task<Result<EmployeeDto>> CreateAsync(EmployeeRequest request, CancellationToken ct);
    Task<Result<EmployeeDto>> UpdateAsync(Guid id, EmployeeUpdateRequest request, CancellationToken ct);
    Task<Result> RetireAsync(Guid id, CancellationToken ct);
    Task<Result<IReadOnlyList<AttendanceRowDto>>> SheetAsync(Guid farmId, DateOnly date, CancellationToken ct);
    Task<Result<AttendanceRowDto>> SetAttendanceAsync(SetAttendanceRequest request, CancellationToken ct);
    Task<Result<WagePaymentDto>> PayAsync(WagePaymentRequest request, CancellationToken ct);
    Task<Result<WageStatementDto>> StatementAsync(Guid employeeId, CancellationToken ct);
}

public sealed class WageService(IAppDbContext db, ICurrentUser currentUser, IClock clock) : IWageService
{
    private const int BackdateDays = 60;

    public async Task<Result<IReadOnlyList<EmployeeDto>>> ListAsync(Guid farmId, CancellationToken ct)
    {
        if (!await db.Farms.AnyAsync(f => f.Id == farmId, ct)) return Errors.NotFound("Farm not found.");
        var employees = await db.Employees.AsNoTracking().Where(e => e.FarmId == farmId && e.IsActive).OrderBy(e => e.Name).ToListAsync(ct);
        var ids = employees.Select(e => e.Id).ToList();
        var attendance = await db.Attendance.AsNoTracking().Where(a => ids.Contains(a.EmployeeId)).ToListAsync(ct);
        var payments = await db.WagePayments.AsNoTracking().Where(p => ids.Contains(p.EmployeeId)).ToListAsync(ct);

        var monthStart = new DateOnly(clock.Today.Year, clock.Today.Month, 1);
        var rows = employees.Select(e =>
        {
            var mine = attendance.Where(a => a.EmployeeId == e.Id).ToList();
            var paid = payments.Where(p => p.EmployeeId == e.Id).ToList();
            var month = mine.Where(a => a.Date >= monthStart).ToList();
            return new EmployeeDto(e.Id, e.FarmId, e.Name, e.Phone, e.DailyWage,
                month.Sum(a => AttendanceRecord.Factor(a.Status)), month.Sum(a => a.Earned),
                paid.Where(p => p.PaymentDate >= monthStart).Sum(p => p.Amount),
                mine.Sum(a => a.Earned) - paid.Sum(p => p.Amount));
        }).ToList();
        return Result<IReadOnlyList<EmployeeDto>>.Success(rows);
    }

    public async Task<Result<EmployeeDto>> CreateAsync(EmployeeRequest r, CancellationToken ct)
    {
        if (!await db.Farms.AnyAsync(f => f.Id == r.FarmId, ct)) return Errors.NotFound("Farm not found.");
        if (r.Id is { } id && await db.ExistsInAnyTenantAsync<Employee>(id, ct)) return Errors.Conflict("This id is already in use.");
        try
        {
            var e = new Employee(currentUser.TenantId, r.Id, r.FarmId, r.Name, r.Phone, r.DailyWage);
            db.Employees.Add(e);
            await db.SaveChangesAsync(ct);
            return Result<EmployeeDto>.Success(new EmployeeDto(e.Id, e.FarmId, e.Name, e.Phone, e.DailyWage, 0, 0, 0, 0));
        }
        catch (DomainException ex)
        {
            return Errors.Validation(ex.Message);
        }
    }

    public async Task<Result<EmployeeDto>> UpdateAsync(Guid id, EmployeeUpdateRequest r, CancellationToken ct)
    {
        var e = await db.Employees.FirstOrDefaultAsync(x => x.Id == id && x.IsActive, ct);
        if (e is null) return Errors.NotFound("Employee not found.");
        try
        {
            e.Update(r.Name, r.Phone, r.DailyWage);
        }
        catch (DomainException ex)
        {
            return Errors.Validation(ex.Message);
        }
        await db.SaveChangesAsync(ct);
        var list = await ListAsync(e.FarmId, ct);
        return Result<EmployeeDto>.Success(list.Value!.First(x => x.Id == id));
    }

    public async Task<Result> RetireAsync(Guid id, CancellationToken ct)
    {
        var e = await db.Employees.FirstOrDefaultAsync(x => x.Id == id && x.IsActive, ct);
        if (e is null) return Result.Failure(Errors.NotFound("Employee not found."));
        e.Retire();
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<AttendanceRowDto>>> SheetAsync(Guid farmId, DateOnly date, CancellationToken ct)
    {
        if (!await db.Farms.AnyAsync(f => f.Id == farmId, ct)) return Errors.NotFound("Farm not found.");
        var employees = await db.Employees.AsNoTracking().Where(e => e.FarmId == farmId && e.IsActive).OrderBy(e => e.Name).ToListAsync(ct);
        var ids = employees.Select(e => e.Id).ToList();
        var marks = await db.Attendance.AsNoTracking().Where(a => a.Date == date && ids.Contains(a.EmployeeId)).ToDictionaryAsync(a => a.EmployeeId, ct);
        var rows = employees.Select(e => new AttendanceRowDto(e.Id, e.Name, e.DailyWage, marks.TryGetValue(e.Id, out var m) ? m.Status : null)).ToList();
        return Result<IReadOnlyList<AttendanceRowDto>>.Success(rows);
    }

    public async Task<Result<AttendanceRowDto>> SetAttendanceAsync(SetAttendanceRequest r, CancellationToken ct)
    {
        var e = await db.Employees.AsNoTracking().FirstOrDefaultAsync(x => x.Id == r.EmployeeId && x.IsActive, ct);
        if (e is null) return Errors.NotFound("Employee not found.");
        var today = clock.Today;
        if (r.Date > today) return Errors.Validation("The date cannot be in the future.");
        if (r.Date < today.AddDays(-BackdateDays)) return Errors.Rule($"Attendance can be at most {BackdateDays} days old.");

        var record = await db.Attendance.FirstOrDefaultAsync(a => a.EmployeeId == e.Id && a.Date == r.Date, ct);
        if (record is null)
        {
            record = new AttendanceRecord(currentUser.TenantId, e.Id, r.Date, r.Status, e.DailyWage);
            db.Attendance.Add(record);
        }
        else
        {
            // The rate stays the one that applied when the day was first marked.
            record.Set(r.Status, record.WageRate);
        }
        await db.SaveChangesAsync(ct);
        return Result<AttendanceRowDto>.Success(new AttendanceRowDto(e.Id, e.Name, e.DailyWage, record.Status));
    }

    public async Task<Result<WagePaymentDto>> PayAsync(WagePaymentRequest r, CancellationToken ct)
    {
        if (r.Id is { } existingId)
        {
            var existing = await db.WagePayments.AsNoTracking().FirstOrDefaultAsync(p => p.Id == existingId, ct);
            if (existing is not null) return Result<WagePaymentDto>.Success(await ToDtoAsync(existing, ct));
            if (await db.ExistsInAnyTenantAsync<WagePayment>(existingId, ct)) return Errors.Conflict("This id is already in use.");
        }

        var e = await db.Employees.AsNoTracking().FirstOrDefaultAsync(x => x.Id == r.EmployeeId && x.IsActive, ct);
        if (e is null) return Errors.NotFound("Employee not found.");
        var today = clock.Today;
        if (r.Date > today) return Errors.Validation("The date cannot be in the future.");
        if (r.Date < today.AddDays(-BackdateDays)) return Errors.Rule($"Payments can be at most {BackdateDays} days old.");

        try
        {
            var payment = new WagePayment(currentUser.TenantId, r.Id, e.Id, r.Date, r.Amount, r.Kind, r.Note);
            if (r.RecordAsExpense)
            {
                var label = r.Kind == WagePaymentKind.Advance ? "Wage advance" : "Wages";
                var expense = new Expense(
                    currentUser.TenantId, payment.Id, e.FarmId, ExpenseScope.Farm, null, null, null, "Labor",
                    ExpenseNature.Operating, AllocationMethod.Equal, r.Amount, r.Date, r.Date, r.Date, e.Name, $"{label}: {e.Name}");
                if (await db.ExistsInAnyTenantAsync<Expense>(expense.Id, ct)) return Errors.Conflict("This id is already in use.");
                db.Expenses.Add(expense);
                payment.LinkExpense(expense.Id);
            }
            db.WagePayments.Add(payment);
            await db.SaveChangesAsync(ct);
            return Result<WagePaymentDto>.Success(await ToDtoAsync(payment, ct));
        }
        catch (DomainException ex)
        {
            return Errors.Validation(ex.Message);
        }
    }

    public async Task<Result<WageStatementDto>> StatementAsync(Guid employeeId, CancellationToken ct)
    {
        var e = await db.Employees.AsNoTracking().FirstOrDefaultAsync(x => x.Id == employeeId, ct);
        if (e is null) return Errors.NotFound("Employee not found.");
        var attendance = await db.Attendance.AsNoTracking().Where(a => a.EmployeeId == employeeId && a.Status != AttendanceStatus.Absent).ToListAsync(ct);
        var payments = await db.WagePayments.AsNoTracking().Where(p => p.EmployeeId == employeeId).ToListAsync(ct);

        var events = attendance
            .Select(a => (Date: a.Date, At: a.CreatedAtUtc, Kind: "Work", Text: a.Status == AttendanceStatus.Present ? "Full day" : "Half day", Earned: a.Earned, Paid: 0m))
            .Concat(payments.Select(p => (Date: p.PaymentDate, At: p.CreatedAtUtc, Kind: "Payment", Text: p.Note ?? p.Kind.ToString(), Earned: 0m, Paid: p.Amount)))
            .OrderBy(x => x.Date).ThenBy(x => x.At).ToList();

        decimal balance = 0;
        var lines = new List<WageStatementLineDto>();
        foreach (var x in events)
        {
            balance += x.Earned - x.Paid;
            lines.Add(new WageStatementLineDto(x.Date, x.Kind, x.Text, x.Earned, x.Paid, balance));
        }
        return Result<WageStatementDto>.Success(new WageStatementDto(e.Id, e.Name, balance, lines));
    }

    private async Task<WagePaymentDto> ToDtoAsync(WagePayment p, CancellationToken ct)
    {
        var name = await db.Employees.AsNoTracking().Where(e => e.Id == p.EmployeeId).Select(e => e.Name).FirstOrDefaultAsync(ct) ?? "";
        return new WagePaymentDto(p.Id, p.EmployeeId, name, p.PaymentDate, p.Amount, p.Kind, p.Note, p.ExpenseId is not null);
    }
}
