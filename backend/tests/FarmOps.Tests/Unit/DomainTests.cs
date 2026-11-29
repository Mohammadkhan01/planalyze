using FarmOps.Domain.Common;
using FarmOps.Domain.Entities;
using FarmOps.Domain.Enums;

namespace FarmOps.Tests.Unit;

public sealed class DomainTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly DateOnly D = new(2026, 6, 1);

    private static Expense NewExpense(decimal amount = 100, ExpenseScope scope = ExpenseScope.Farm, Guid? unit = null, Guid? cycle = null,
        EnterpriseType? ent = null, DateOnly? to = null) =>
        new(Tenant, null, Guid.NewGuid(), scope, ent, unit, cycle, "Feed", ExpenseNature.Operating, AllocationMethod.Equal,
            amount, D, D, to ?? D, "  Vendor  ", "  ");

    [Fact]
    public void Expense_rules()
    {
        Assert.Throws<DomainException>(() => NewExpense(0));
        Assert.Throws<DomainException>(() => NewExpense(-5));
        Assert.Throws<DomainException>(() => NewExpense(1.234m));
        Assert.Throws<DomainException>(() => NewExpense(scope: ExpenseScope.Unit));
        Assert.Throws<DomainException>(() => NewExpense(scope: ExpenseScope.Cycle));
        Assert.Throws<DomainException>(() => NewExpense(scope: ExpenseScope.Enterprise));
        Assert.Throws<DomainException>(() => NewExpense(to: D.AddDays(-1)));
    }

    [Fact]
    public void Expense_clears_fields_that_do_not_belong_to_its_scope_and_trims_text()
    {
        var e = NewExpense(scope: ExpenseScope.Farm, unit: Guid.NewGuid(), cycle: Guid.NewGuid(), ent: EnterpriseType.Fish);

        Assert.Null(e.UnitId);
        Assert.Null(e.CycleId);
        Assert.Null(e.Enterprise);
        Assert.Equal("Vendor", e.Vendor);
        Assert.Null(e.Note);
    }

    [Fact]
    public void Adjustment_points_at_the_original_and_may_be_negative()
    {
        var original = NewExpense(1000);
        var adjustment = original.CreateAdjustment(-200, "refund");
        var second = adjustment.CreateAdjustment(50, null);

        Assert.Equal(-200, adjustment.Amount);
        Assert.Equal(original.Id, adjustment.AdjustsId);
        Assert.Equal(original.Id, second.AdjustsId);
        Assert.Equal(original.CoverageStart, adjustment.CoverageStart);
        Assert.Throws<DomainException>(() => original.CreateAdjustment(0, null));
    }

    [Fact]
    public void Cycle_lifecycle()
    {
        var cycle = new ProductionCycle(Tenant, Guid.NewGuid(), Guid.NewGuid(), EnterpriseType.Fish, " Batch ", D, 500);
        Assert.Equal("Batch", cycle.Name);
        Assert.True(cycle.IsActiveOn(D));
        Assert.False(cycle.IsActiveOn(D.AddDays(-1)));

        Assert.Throws<DomainException>(() => cycle.Close(D.AddDays(-1)));
        cycle.Close(D.AddDays(30));
        Assert.Equal(CycleStatus.Closed, cycle.Status);
        Assert.True(cycle.IsActiveOn(D.AddDays(30)));
        Assert.False(cycle.IsActiveOn(D.AddDays(31)));
        Assert.Throws<DomainException>(() => cycle.Close(D.AddDays(40)));
        Assert.Throws<DomainException>(() => new ProductionCycle(Tenant, Guid.NewGuid(), Guid.NewGuid(), EnterpriseType.Fish, "x", D, 0));
    }

    [Fact]
    public void Sale_computes_amount_and_validates_payment()
    {
        var sale = new Sale(Tenant, null, Guid.NewGuid(), D, "Rui", 12.5m, "kg", 180.40m, " Trader ", 1000);
        Assert.Equal(2255.00m, sale.Amount);
        Assert.Equal(1255.00m, sale.Due);
        Assert.Equal("Trader", sale.Buyer);

        Assert.Throws<DomainException>(() => new Sale(Tenant, null, Guid.NewGuid(), D, "Rui", 1, "kg", 10, null, 11));
        Assert.Throws<DomainException>(() => new Sale(Tenant, null, Guid.NewGuid(), D, "Rui", 0, "kg", 10, null, 0));
        Assert.Throws<DomainException>(() => new Sale(Tenant, null, Guid.NewGuid(), D, " ", 1, "kg", 10, null, 0));
    }

    [Theory]
    [InlineData(12.34, 1234)]
    [InlineData(0.01, 1)]
    [InlineData(-5.5, -550)]
    public void Money_converts_to_exact_minor_units(double amount, long minor)
    {
        Assert.Equal(minor, Money.ToMinor((decimal)amount));
        Assert.Equal((decimal)amount, Money.FromMinor(minor));
    }

    [Fact]
    public void Unit_and_farm_validation()
    {
        Assert.Throws<DomainException>(() => new ProductionUnit(Tenant, Guid.NewGuid(), " ", UnitType.Pond, null));
        Assert.Throws<DomainException>(() => new ProductionUnit(Tenant, Guid.NewGuid(), "P", UnitType.Pond, 0));
        Assert.Throws<DomainException>(() => new Farm(Tenant, "", null));
    }
}
