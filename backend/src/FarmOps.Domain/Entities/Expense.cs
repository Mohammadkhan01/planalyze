using FarmOps.Domain.Common;
using FarmOps.Domain.Enums;

namespace FarmOps.Domain.Entities;

/// <summary>
/// Append-only. Corrections are new rows with <see cref="AdjustsId"/> pointing at the original and a signed delta amount.
/// </summary>
public sealed class Expense : TenantEntity
{
    private Expense() : base(Guid.Empty) { }

    public Expense(
        Guid tenantId, Guid? id, Guid farmId, ExpenseScope scope, EnterpriseType? enterprise, Guid? unitId, Guid? cycleId,
        string category, ExpenseNature nature, AllocationMethod method, decimal amount,
        DateOnly expenseDate, DateOnly coverageStart, DateOnly coverageEnd,
        string? vendor, string? note, Guid? adjustsId = null, decimal onCredit = 0m, Guid? accountId = null) : base(tenantId)
    {
        if (id is { } given) Id = given;

        if (amount == 0) throw new DomainException("Amount cannot be zero.");
        if (adjustsId is null && amount < 0) throw new DomainException("Amount must be positive.");
        if (!Money.HasValidScale(amount)) throw new DomainException("Amount can have at most 2 decimal places.");
        if (coverageEnd < coverageStart) throw new DomainException("Coverage end cannot be before coverage start.");
        if (string.IsNullOrWhiteSpace(category)) throw new DomainException("Category is required.");
        if (onCredit != 0 && (amount <= 0 || onCredit < 0 || onCredit > amount || !Money.HasValidScale(onCredit)))
            throw new DomainException("The amount left unpaid must be between zero and the amount, with at most 2 decimal places.");
        if (onCredit > 0 && string.IsNullOrWhiteSpace(vendor)) throw new DomainException("Enter the supplier's name to buy on credit.");

        switch (scope)
        {
            case ExpenseScope.Enterprise when enterprise is null:
                throw new DomainException("Enterprise scope requires an enterprise type.");
            case ExpenseScope.Unit when unitId is null:
                throw new DomainException("Unit scope requires a unit.");
            case ExpenseScope.Cycle when cycleId is null:
                throw new DomainException("Cycle scope requires a cycle.");
        }

        FarmId = farmId;
        Scope = scope;
        Enterprise = scope == ExpenseScope.Enterprise ? enterprise : null;
        UnitId = scope == ExpenseScope.Unit ? unitId : null;
        CycleId = scope == ExpenseScope.Cycle ? cycleId : null;
        Category = category.Trim();
        Nature = nature;
        Method = method;
        Amount = amount;
        ExpenseDate = expenseDate;
        CoverageStart = coverageStart;
        CoverageEnd = coverageEnd;
        Vendor = string.IsNullOrWhiteSpace(vendor) ? null : vendor.Trim();
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        AdjustsId = adjustsId;
        OnCredit = onCredit;
        AccountId = accountId;
    }

    public Guid FarmId { get; private set; }
    public ExpenseScope Scope { get; private set; }
    public EnterpriseType? Enterprise { get; private set; }
    public Guid? UnitId { get; private set; }
    public Guid? CycleId { get; private set; }
    public string Category { get; private set; } = string.Empty;
    public ExpenseNature Nature { get; private set; }
    public AllocationMethod Method { get; private set; }
    public decimal Amount { get; private set; }
    public DateOnly ExpenseDate { get; private set; }

    /// <summary>First and last day the cost relates to (e.g. a whole month for an electricity bill).</summary>
    public DateOnly CoverageStart { get; private set; }
    public DateOnly CoverageEnd { get; private set; }

    public string? Vendor { get; private set; }
    public string? Note { get; private set; }
    public Guid? AdjustsId { get; private set; }

    /// <summary>The part of the bill not paid on the day. It is what the supplier is owed until later payments cover it.</summary>
    public decimal OnCredit { get; private set; }

    /// <summary>Where the money came from. Empty means the cash box.</summary>
    public Guid? AccountId { get; private set; }

    public Expense CreateAdjustment(decimal delta, string? note, Guid? id = null) =>
        new(TenantId, id, FarmId, Scope, Enterprise, UnitId, CycleId, Category, Nature, Method, delta,
            ExpenseDate, CoverageStart, CoverageEnd, Vendor, note, adjustsId: AdjustsId ?? Id, accountId: AccountId);
}
