using FarmOps.Domain.Common;
using FarmOps.Domain.Enums;

namespace FarmOps.Domain.Entities;

public sealed class Employee : TenantEntity
{
    private Employee() : base(Guid.Empty) { }

    public Employee(Guid tenantId, Guid? id, Guid farmId, string name, string? phone, decimal dailyWage) : base(tenantId)
    {
        if (id is { } given) Id = given;
        FarmId = farmId;
        Update(name, phone, dailyWage);
    }

    public Guid FarmId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string? Phone { get; private set; }
    public decimal DailyWage { get; private set; }
    public bool IsActive { get; private set; } = true;

    public void Update(string name, string? phone, decimal dailyWage)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new DomainException("Name is required.");
        if (dailyWage < 0) throw new DomainException("The daily wage cannot be negative.");
        if (!Money.HasValidScale(dailyWage)) throw new DomainException("Money values can have at most 2 decimal places.");
        Name = name.Trim();
        Phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
        DailyWage = dailyWage;
    }

    public void Retire() => IsActive = false;
}

/// <summary>One person, one day. The wage rate is copied in, so changing the rate later never rewrites what past days earned.</summary>
public sealed class AttendanceRecord : TenantEntity
{
    private AttendanceRecord() : base(Guid.Empty) { }

    public AttendanceRecord(Guid tenantId, Guid employeeId, DateOnly date, AttendanceStatus status, decimal wageRate) : base(tenantId)
    {
        EmployeeId = employeeId;
        Date = date;
        Status = status;
        WageRate = wageRate;
    }

    public Guid EmployeeId { get; private set; }
    public DateOnly Date { get; private set; }
    public AttendanceStatus Status { get; private set; }
    public decimal WageRate { get; private set; }

    public decimal Earned => decimal.Round(WageRate * Factor(Status), Money.Scale, MidpointRounding.AwayFromZero);

    public void Set(AttendanceStatus status, decimal wageRate)
    {
        Status = status;
        WageRate = wageRate;
    }

    public static decimal Factor(AttendanceStatus status) => status switch
    {
        AttendanceStatus.Present => 1m,
        AttendanceStatus.HalfDay => 0.5m,
        _ => 0m
    };
}

public sealed class WagePayment : TenantEntity
{
    private WagePayment() : base(Guid.Empty) { }

    public WagePayment(Guid tenantId, Guid? id, Guid employeeId, DateOnly date, decimal amount, WagePaymentKind kind, string? note) : base(tenantId)
    {
        if (id is { } given) Id = given;
        if (amount <= 0) throw new DomainException("Amount must be greater than zero.");
        if (!Money.HasValidScale(amount)) throw new DomainException("Money values can have at most 2 decimal places.");
        EmployeeId = employeeId;
        PaymentDate = date;
        Amount = amount;
        Kind = kind;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }

    public Guid EmployeeId { get; private set; }
    public DateOnly PaymentDate { get; private set; }
    public decimal Amount { get; private set; }
    public WagePaymentKind Kind { get; private set; }
    public string? Note { get; private set; }

    /// <summary>The Labor expense booked when the payment was made (cash basis).</summary>
    public Guid? ExpenseId { get; private set; }

    public void LinkExpense(Guid expenseId) => ExpenseId = expenseId;
}
