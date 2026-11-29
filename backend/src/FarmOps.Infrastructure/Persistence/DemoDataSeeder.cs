using Microsoft.EntityFrameworkCore;
using FarmOps.Application.Abstractions;
using FarmOps.Domain.Entities;
using FarmOps.Domain.Enums;

namespace FarmOps.Infrastructure.Persistence;

/// <summary>A small demo tenant so the dashboard has something to show. Safe to run repeatedly.</summary>
public static class DemoDataSeeder
{
    public const string DemoEmail = "demo@farmops.local";
    public const string DemoPassword = "Demo-pass-123";

    public static async Task SeedAsync(
        DbContextOptions<AppDbContext> options, IPasswordService passwords, IClock clock, CancellationToken ct)
    {
        await using (var check = new AppDbContext(options, new SeedUser(Guid.Empty)))
        {
            if (await check.Users.AnyAsync(u => u.Email == DemoEmail, ct)) return;
        }

        var tenant = new Tenant("Green Valley Farm");
        await using var db = new AppDbContext(options, new SeedUser(tenant.Id));

        var today = clock.Today;
        var monthStart = new DateOnly(today.Year, today.Month, 1);

        db.Tenants.Add(tenant);
        db.Users.Add(new User(tenant.Id, DemoEmail, "Demo Owner", passwords.Hash(DemoPassword), UserRole.Owner));
        db.Users.Add(new User(tenant.Id, "worker@farmops.local", "Demo Worker", passwords.Hash(DemoPassword), UserRole.Worker));

        var farm = new Farm(tenant.Id, "Green Valley", "Mymensingh");
        var pond = new ProductionUnit(tenant.Id, farm.Id, "Pond 1", UnitType.Pond, 40);
        var shed = new ProductionUnit(tenant.Id, farm.Id, "Poultry shed 1", UnitType.Shed, 12);
        var plot = new ProductionUnit(tenant.Id, farm.Id, "Vegetable plot A", UnitType.Plot, 20);
        db.Farms.Add(farm);
        db.Units.AddRange(pond, shed, plot);

        var fish = new ProductionCycle(tenant.Id, farm.Id, pond.Id, EnterpriseType.Fish, "Rui and Katla batch", today.AddDays(-45), 8000);
        var broiler = new ProductionCycle(tenant.Id, farm.Id, shed.Id, EnterpriseType.Poultry, "Broiler batch 7", today.AddDays(-20), 1500);
        var tomato = new ProductionCycle(tenant.Id, farm.Id, plot.Id, EnterpriseType.Vegetable, "Tomato season", today.AddDays(-30), null);
        db.Cycles.AddRange(fish, broiler, tomato);

        Expense Cost(ExpenseScope scope, Guid? unit, Guid? cycle, EnterpriseType? ent, string category, decimal amount,
            DateOnly date, DateOnly start, DateOnly end, string note, ExpenseNature nature = ExpenseNature.Operating,
            AllocationMethod method = AllocationMethod.Equal) =>
            new(tenant.Id, null, farm.Id, scope, ent, unit, cycle, category, nature, method, amount, date, start, end, null, note);

        var ago = (int d) => today.AddDays(-d);
        db.Expenses.AddRange(
            Cost(ExpenseScope.Farm, null, null, null, "Electricity", 6000, today, monthStart, today, "Electricity bill, month to date"),
            Cost(ExpenseScope.Farm, null, null, null, "Labor", 15000, today, monthStart, today, "Workers' wages, month to date", method: AllocationMethod.HeadCount),
            Cost(ExpenseScope.Cycle, null, broiler.Id, null, "Feed", 42000, ago(10), ago(10), ago(10), "Broiler starter feed"),
            Cost(ExpenseScope.Cycle, null, fish.Id, null, "Feed", 18000, ago(12), ago(12), ago(12), "Fish feed, 8 bags"),
            Cost(ExpenseScope.Cycle, null, tomato.Id, null, "Seed", 3500, ago(28), ago(28), ago(28), "Tomato seedlings"),
            Cost(ExpenseScope.Unit, pond.Id, null, null, "Repair", 4500, ago(5), ago(5), ago(5), "Pond 1 fence repair"),
            Cost(ExpenseScope.Enterprise, null, null, EnterpriseType.Fish, "Fertilizer", 2400, ago(8), ago(8), ago(8), "Lime for ponds"),
            Cost(ExpenseScope.Farm, null, null, null, "Equipment", 22000, ago(15), ago(15), ago(15), "Water pump purchase", nature: ExpenseNature.Capital));

        db.Sales.AddRange(
            new Sale(tenant.Id, null, tomato.Id, ago(6), "Tomato", 120, "kg", 60, "Local market", 7200),
            new Sale(tenant.Id, null, fish.Id, ago(3), "Rui", 80, "kg", 180, "Fish trader", 10000));

        await db.SaveChangesAsync(ct);
    }

    private sealed class SeedUser(Guid tenantId) : ICurrentUser
    {
        public bool IsAuthenticated => tenantId != Guid.Empty;
        public Guid UserId => Guid.Empty;
        public Guid TenantId => tenantId;
        public UserRole Role => UserRole.Owner;
    }
}
