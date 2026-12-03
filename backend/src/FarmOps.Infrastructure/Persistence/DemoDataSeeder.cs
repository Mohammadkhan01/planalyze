using Microsoft.EntityFrameworkCore;
using FarmOps.Application.Abstractions;
using FarmOps.Domain.Entities;
using FarmOps.Domain.Enums;

namespace FarmOps.Infrastructure.Persistence;

/// <summary>A mixed-farm demo business (cattle, goats, poultry, fish, vegetables) so every screen has something to show. Safe to run repeatedly.</summary>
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

        var tenant = new Tenant("Huzaif & Manha Farm");
        await using var db = new AppDbContext(options, new SeedUser(tenant.Id));

        var today = clock.Today;
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var lastMonthStart = monthStart.AddMonths(-1);
        var lastMonthEnd = monthStart.AddDays(-1);
        DateOnly Ago(int days) => today.AddDays(-days);

        db.Tenants.Add(tenant);
        var owner = new User(tenant.Id, DemoEmail, "Huzaif", passwords.Hash(DemoPassword), UserRole.Owner);
        db.Users.Add(owner);
        db.Users.Add(new User(tenant.Id, "manager@farmops.local", "Manha", passwords.Hash(DemoPassword), UserRole.Manager));
        var worker = new User(tenant.Id, "worker@farmops.local", "Farm Worker", passwords.Hash(DemoPassword), UserRole.Worker);
        db.Users.Add(worker);

        var farm = new Farm(tenant.Id, "Huzaif & Manha Farm", "Mymensingh");
        db.Farms.Add(farm);

        ProductionUnit Unit(string name, UnitType type, decimal area) => new(tenant.Id, farm.Id, name, type, area);
        var pond = Unit("Pond 1", UnitType.Pond, 40);
        var cattleShed = Unit("Cattle shed", UnitType.Herd, 30);
        var goatPen = Unit("Goat pen", UnitType.Pen, 18);
        var poultryShed = Unit("Poultry shed 1", UnitType.Shed, 12);
        var plotA = Unit("Vegetable plot A", UnitType.Plot, 20);
        var plotB = Unit("Vegetable plot B", UnitType.Plot, 14);
        db.Units.AddRange(pond, cattleShed, goatPen, poultryShed, plotA, plotB);

        ProductionCycle Cycle(ProductionUnit unit, EnterpriseType type, string name, int startedDaysAgo, decimal? head) =>
            new(tenant.Id, farm.Id, unit.Id, type, name, Ago(startedDaysAgo), head);

        var cattle = Cycle(cattleShed, EnterpriseType.Cattle, "Dairy cows", 120, 6);
        var goats = Cycle(goatPen, EnterpriseType.Goat, "Black Bengal goats", 75, 14);
        var broiler = Cycle(poultryShed, EnterpriseType.Poultry, "Broiler batch 7", 20, 1500);
        var oldBroiler = Cycle(poultryShed, EnterpriseType.Poultry, "Broiler batch 6", 75, 1400);
        oldBroiler.Close(Ago(30));
        var fish = Cycle(pond, EnterpriseType.Fish, "Rui and Katla batch", 55, 8000);
        var tomato = Cycle(plotA, EnterpriseType.Vegetable, "Tomato season", 40, null);
        var brinjal = Cycle(plotB, EnterpriseType.Vegetable, "Brinjal season", 35, null);
        cattle.SetForecast(Ago(-120), 260000);
        goats.SetForecast(Ago(-45), 190000);
        broiler.SetForecast(Ago(-15), 480000);
        fish.SetForecast(Ago(-65), 260000);
        tomato.SetForecast(Ago(-25), 52000);
        brinjal.SetForecast(Ago(-30), 12000);
        db.Cycles.AddRange(cattle, goats, broiler, oldBroiler, fish, tomato, brinjal);

        Expense Cost(ExpenseScope scope, Guid? unit, Guid? cycle, EnterpriseType? ent, string category, decimal amount,
            DateOnly date, DateOnly start, DateOnly end, string note, string? vendor = null,
            ExpenseNature nature = ExpenseNature.Operating, AllocationMethod method = AllocationMethod.Equal) =>
            new(tenant.Id, null, farm.Id, scope, ent, unit, cycle, category, nature, method, amount, date, start, end, vendor, note);

        db.Expenses.AddRange(
            Cost(ExpenseScope.Farm, null, null, null, "Electricity", 5200, lastMonthEnd, lastMonthStart, lastMonthEnd, "Electricity bill, last month", "PBS"),
            Cost(ExpenseScope.Farm, null, null, null, "Electricity", 6000, today, monthStart, today, "Electricity bill, month to date", "PBS"),
            Cost(ExpenseScope.Farm, null, null, null, "Labor", 24000, lastMonthEnd, lastMonthStart, lastMonthEnd, "Workers' wages, last month", method: AllocationMethod.HeadCount),
            Cost(ExpenseScope.Farm, null, null, null, "Labor", 15000, today, monthStart, today, "Workers' wages, month to date", method: AllocationMethod.HeadCount),
            Cost(ExpenseScope.Farm, null, null, null, "Fuel", 3800, Ago(9), Ago(9), Ago(9), "Diesel for pump and van", "Rahim Filling Station"),
            Cost(ExpenseScope.Farm, null, null, null, "Equipment", 22000, Ago(15), Ago(15), Ago(15), "Water pump purchase", "Hasan Traders", ExpenseNature.Capital),
            Cost(ExpenseScope.Farm, null, null, null, "Other", 4000, Ago(7), Ago(7), Ago(7), "Family expense paid from farm cash", null, ExpenseNature.NonFarm),

            Cost(ExpenseScope.Cycle, null, cattle.Id, null, "Feed", 36000, Ago(11), Ago(31), Ago(11), "Cattle feed and straw, 3 weeks", "Mamun Feed Store"),
            Cost(ExpenseScope.Cycle, null, cattle.Id, null, "Medicine", 3200, Ago(24), Ago(24), Ago(24), "Deworming and vitamins", "Dr. Karim"),
            Cost(ExpenseScope.Cycle, null, cattle.Id, null, "Feed", 33000, Ago(45), Ago(65), Ago(45), "Cattle feed and straw, previous 3 weeks", "Mamun Feed Store"),
            Cost(ExpenseScope.Cycle, null, goats.Id, null, "Feed", 11500, Ago(13), Ago(13), Ago(13), "Goat feed and fodder", "Mamun Feed Store"),
            Cost(ExpenseScope.Cycle, null, goats.Id, null, "Medicine", 1800, Ago(30), Ago(30), Ago(30), "PPR vaccination", "Dr. Karim"),
            Cost(ExpenseScope.Cycle, null, broiler.Id, null, "Feed", 42000, Ago(10), Ago(10), Ago(10), "Broiler starter feed", "Mamun Feed Store"),
            Cost(ExpenseScope.Cycle, null, broiler.Id, null, "Seed", 60000, Ago(20), Ago(20), Ago(20), "1500 day-old chicks", "Provati Hatchery"),
            Cost(ExpenseScope.Cycle, null, oldBroiler.Id, null, "Feed", 98000, Ago(45), Ago(45), Ago(45), "Broiler feed, batch 6", "Mamun Feed Store"),
            Cost(ExpenseScope.Cycle, null, oldBroiler.Id, null, "Seed", 56000, Ago(75), Ago(75), Ago(75), "1400 day-old chicks", "Provati Hatchery"),
            Cost(ExpenseScope.Cycle, null, fish.Id, null, "Feed", 18000, Ago(12), Ago(12), Ago(12), "Fish feed, 8 bags"),
            Cost(ExpenseScope.Cycle, null, fish.Id, null, "Seed", 24000, Ago(55), Ago(55), Ago(55), "Rui and Katla fingerlings", "Bhaluka Nursery"),
            Cost(ExpenseScope.Cycle, null, tomato.Id, null, "Seed", 3500, Ago(38), Ago(38), Ago(38), "Tomato seedlings"),
            Cost(ExpenseScope.Cycle, null, brinjal.Id, null, "Seed", 2200, Ago(33), Ago(33), Ago(33), "Brinjal seedlings"),
            Cost(ExpenseScope.Unit, pond.Id, null, null, "Repair", 4500, Ago(5), Ago(5), Ago(5), "Pond 1 fence repair"),
            Cost(ExpenseScope.Enterprise, null, null, EnterpriseType.Fish, "Fertilizer", 2400, Ago(8), Ago(8), Ago(8), "Lime for ponds"),
            Cost(ExpenseScope.Enterprise, null, null, EnterpriseType.Vegetable, "Fertilizer", 5600, Ago(20), Ago(20), Ago(20), "Urea and cow-dung compost for both plots", method: AllocationMethod.Area),
            Cost(ExpenseScope.Enterprise, null, null, EnterpriseType.Vegetable, "Water", 1800, today, monthStart, today, "Irrigation pump running cost", method: AllocationMethod.Area));

        db.Sales.AddRange(
            new Sale(tenant.Id, null, cattle.Id, Ago(18), "Milk", 420, "liter", 70, "Dairy collection centre", 29400),
            new Sale(tenant.Id, null, cattle.Id, Ago(4), "Milk", 380, "liter", 72, "Dairy collection centre", 20000),
            new Sale(tenant.Id, null, goats.Id, Ago(16), "Goat", 3, "head", 14500, "Local trader", 43500),
            new Sale(tenant.Id, null, oldBroiler.Id, Ago(30), "Broiler", 2600, "kg", 175, "Wholesale market", 455000),
            new Sale(tenant.Id, null, tomato.Id, Ago(6), "Tomato", 120, "kg", 60, "Local market", 7200),
            new Sale(tenant.Id, null, brinjal.Id, Ago(4), "Brinjal", 90, "kg", 45, "Local market", 4050),
            new Sale(tenant.Id, null, fish.Id, Ago(3), "Rui", 80, "kg", 180, "Fish trader", 10000));

        (string Title, string Start, string End)[] routine =
        [
            ("Milk the cows (গরুর দুধ দোয়ানো)", "05:00", "06:00"),
            ("Clean the sheds (শেড পরিষ্কার)", "06:00", "08:00"),
            ("Cut grass for the animals (ঘাস কাটা)", "08:00", "09:00"),
            ("Feed animals and poultry (খাবার দেওয়া)", "09:00", "10:00"),
            ("Prune vegetables and trees (সবজি ও গাছ ছাঁটাই)", "10:00", "12:00"),
            ("Check the pond, water and fish feed (পুকুর দেখা)", "12:00", "13:00"),
            ("Collect eggs and vegetables (ডিম ও সবজি সংগ্রহ)", "14:00", "16:00"),
            ("Evening check and lock up (সন্ধ্যার পরিদর্শন)", "17:30", "18:30"),
        ];
        var routineTasks = routine
            .Select(r => new RoutineTask(tenant.Id, farm.Id, r.Title, TimeOnly.Parse(r.Start), TimeOnly.Parse(r.End)))
            .ToList();
        db.RoutineTasks.AddRange(routineTasks);
        foreach (var task in routineTasks.Take(4))
            db.RoutineCompletions.Add(new RoutineCompletion(tenant.Id, task.Id, today, worker.Id, worker.DisplayName, clock.UtcNow));
        foreach (var task in routineTasks.Take(7))
            db.RoutineCompletions.Add(new RoutineCompletion(tenant.Id, task.Id, Ago(1), worker.Id, worker.DisplayName, clock.UtcNow.AddDays(-1)));

        CollectionEntry Collected(CollectionKind kind, string product, decimal qty, string unit, ProductionCycle? cycle, int daysAgo, string? buyer = null, decimal rate = 0, decimal received = 0)
        {
            var entry = new CollectionEntry(tenant.Id, null, farm.Id, cycle?.Id, Ago(daysAgo), kind, product, qty, unit, null, worker.Id, worker.DisplayName);
            if (buyer is not null)
            {
                var sale = new Sale(tenant.Id, entry.Id, cycle!.Id, Ago(daysAgo), product, qty, unit, rate, buyer, received);
                db.Sales.Add(sale);
                entry.LinkSale(sale.Id);
            }
            return entry;
        }

        db.Collections.AddRange(
            Collected(CollectionKind.Milk, "Milk", 24, "liter", cattle, 2, "Rahim Bepary", 70, 1000),
            Collected(CollectionKind.Milk, "Milk", 22, "liter", cattle, 1, "Rahim Bepary", 70, 1000),
            Collected(CollectionKind.Milk, "Milk", 23, "liter", cattle, 0, "Rahim Bepary", 70, 1000),
            Collected(CollectionKind.Eggs, "Eggs", 96, "pcs", null, 1),
            Collected(CollectionKind.Eggs, "Eggs", 104, "pcs", null, 0),
            Collected(CollectionKind.Vegetable, "Tomato", 18, "kg", tomato, 0),
            Collected(CollectionKind.Vegetable, "Brinjal", 12, "kg", brinjal, 0));
        db.BuyerPayments.Add(new BuyerPayment(tenant.Id, null, farm.Id, "Rahim Bepary", Ago(1), 500, "Part of the milk bill", worker.Id, worker.DisplayName));

        db.Sales.AddRange(
            new Sale(tenant.Id, null, goats.Id, Ago(12), "Goat", 1, "head", 15000, "Rahim", 15000),
            new Sale(tenant.Id, null, goats.Id, Ago(20), "Goat", 1, "head", 14000, "Salam Trader", 4000));

        LivestockEvent Herd(ProductionCycle cycle, LivestockEventKind kind, int count, int daysAgo, string? note = null) =>
            new(tenant.Id, null, cycle.Id, Ago(daysAgo), kind, count, note, worker.Id, worker.DisplayName);
        db.LivestockEvents.AddRange(
            Herd(goats, LivestockEventKind.Birth, 2, 20, "Two kids born"),
            Herd(goats, LivestockEventKind.Death, 1, 9, "Weak kid"),
            Herd(broiler, LivestockEventKind.Death, 40, 8, "Heat stress"),
            Herd(broiler, LivestockEventKind.Death, 18, 3),
            Herd(cattle, LivestockEventKind.Birth, 1, 40, "Calf born"));

        InventoryItem Item(string name, StockCategory category, string unit, decimal reorder) => new(tenant.Id, null, farm.Id, name, category, unit, reorder);
        var broilerFeed = Item("Broiler feed", StockCategory.Feed, "kg", 200);
        var goatFeed = Item("Goat feed", StockCategory.Feed, "kg", 60);
        var vaccine = Item("Newcastle vaccine", StockCategory.Medicine, "dose", 500);
        db.InventoryItems.AddRange(broilerFeed, goatFeed, vaccine);

        StockMovement Stock(InventoryItem item, StockMovementKind kind, decimal qty, int daysAgo, decimal? cost = null, ProductionCycle? cycle = null) =>
            new(tenant.Id, null, item.Id, Ago(daysAgo), kind, qty, cost, cycle?.Id, null, worker.Id, worker.DisplayName);
        db.StockMovements.AddRange(
            Stock(broilerFeed, StockMovementKind.In, 1000, 10, 42000),
            Stock(broilerFeed, StockMovementKind.Use, 120, 8, null, broiler),
            Stock(broilerFeed, StockMovementKind.Use, 130, 5, null, broiler),
            Stock(broilerFeed, StockMovementKind.Use, 150, 2, null, broiler),
            Stock(broilerFeed, StockMovementKind.Use, 440, 0, null, broiler),
            Stock(goatFeed, StockMovementKind.In, 300, 13, 11500),
            Stock(goatFeed, StockMovementKind.Use, 90, 6, null, goats),
            Stock(vaccine, StockMovementKind.In, 3000, 18, 4500),
            Stock(vaccine, StockMovementKind.Use, 1500, 17, null, broiler));

        var abdul = new Employee(tenant.Id, null, farm.Id, "Abdul Karim", "01711-000000", 600);
        var jahid = new Employee(tenant.Id, null, farm.Id, "Jahid Hasan", "01811-000000", 500);
        db.Employees.AddRange(abdul, jahid);
        for (var d = 1; d <= 14; d++)
        {
            db.Attendance.Add(new AttendanceRecord(tenant.Id, abdul.Id, Ago(d), d % 7 == 0 ? AttendanceStatus.Absent : AttendanceStatus.Present, abdul.DailyWage));
            db.Attendance.Add(new AttendanceRecord(tenant.Id, jahid.Id, Ago(d), d % 5 == 0 ? AttendanceStatus.HalfDay : AttendanceStatus.Present, jahid.DailyWage));
        }
        db.WagePayments.Add(new WagePayment(tenant.Id, null, abdul.Id, Ago(1), 7000, WagePaymentKind.Salary, "Two weeks"));
        db.WagePayments.Add(new WagePayment(tenant.Id, null, jahid.Id, Ago(10), 1000, WagePaymentKind.Advance, "Advance for family"));

        SeedAnimalsAndAccounts(db, tenant.Id, farm.Id, owner, worker, cattle, Ago);

        await db.SaveChangesAsync(ct);
    }

    private static void SeedAnimalsAndAccounts(
        AppDbContext db, Guid tenantId, Guid farmId, User owner, User worker, ProductionCycle dairyCycle, Func<int, DateOnly> ago)
    {
        var fatteningShed = new ProductionUnit(tenantId, farmId, "Fattening shed", UnitType.Herd, 25);
        var eidBulls = new ProductionCycle(tenantId, farmId, fatteningShed.Id, EnterpriseType.Cattle, "Eid fattening bulls", ago(95), 3);
        eidBulls.SetForecast(ago(-60), 420000);
        db.Units.Add(fatteningShed);
        db.Cycles.Add(eidBulls);

        Animal Cow(string tag, string? name, AnimalSex sex, string? breed, int ageDays, AnimalPurpose purpose, Guid? cycle,
            Guid? sire = null, Guid? dam = null, string? sireText = null, string? damText = null, decimal? bought = null, decimal? target = null) =>
            new(tenantId, null, farmId, EnterpriseType.Cattle,
                new AnimalProfile(tag, name, sex, breed, ago(ageDays), purpose, sire, dam, sireText, damText,
                    bought is null ? null : ago(ageDays > 400 ? 400 : ageDays), bought, target, cycle, null));

        var lali = Cow("C-01", "Lali", AnimalSex.Female, "Holstein cross", 1500, AnimalPurpose.Dairy, dairyCycle.Id, sireText: "Local bull");
        var moti = Cow("C-02", "Moti", AnimalSex.Female, "Sahiwal cross", 1300, AnimalPurpose.Dairy, dairyCycle.Id, damText: "Lali's mother");
        var kali = Cow("C-03", "Kali", AnimalSex.Female, "Holstein cross", 1100, AnimalPurpose.Dairy, dairyCycle.Id, dam: lali.Id, sireText: "AI straw, Holstein");
        var calf = Cow("C-04", null, AnimalSex.Female, "Sahiwal cross", 40, AnimalPurpose.Dairy, dairyCycle.Id, dam: moti.Id, sireText: "AI straw, Sahiwal");
        var bull1 = Cow("B-01", "Raja", AnimalSex.Male, "Local", 700, AnimalPurpose.Fattening, eidBulls.Id, bought: 90000, target: 190000);
        var bull2 = Cow("B-02", "Shona", AnimalSex.Male, "Brahman cross", 760, AnimalPurpose.Fattening, eidBulls.Id, bought: 105000, target: 220000);
        var bull3 = Cow("B-03", null, AnimalSex.Male, "Local", 650, AnimalPurpose.Fattening, eidBulls.Id, bought: 85000);
        db.Animals.AddRange(lali, moti, kali, calf, bull1, bull2, bull3);

        void Weigh(Animal a, int daysAgo, decimal kg) =>
            db.AnimalWeights.Add(new AnimalWeight(tenantId, null, a.Id, ago(daysAgo), kg, null, worker.Id, worker.DisplayName));
        foreach (var (animal, start) in new[] { (bull1, 285m), (bull2, 310m), (bull3, 270m) })
        {
            Weigh(animal, 90, start);
            Weigh(animal, 60, start + 24);
            Weigh(animal, 30, start + 51);
            Weigh(animal, 4, start + (animal == bull3 ? 52 : 82));
        }
        Weigh(lali, 20, 410);
        Weigh(moti, 20, 385);
        Weigh(calf, 38, 28);
        Weigh(calf, 3, 52);

        var litresMorning = new[] { (lali, 7.5m), (moti, 6m), (kali, 5m) };
        for (var d = 0; d < 7; d++)
        foreach (var (cow, litres) in litresMorning)
        {
            var wobble = (d % 3 - 1) * 0.5m;
            db.AnimalMilks.Add(new AnimalMilk(tenantId, null, cow.Id, ago(d), MilkSession.Morning, litres + wobble, worker.Id, worker.DisplayName));
            db.AnimalMilks.Add(new AnimalMilk(tenantId, null, cow.Id, ago(d), MilkSession.Evening, litres - 1.5m + wobble, worker.Id, worker.DisplayName));
        }

        db.AnimalEvents.AddRange(
            new AnimalEvent(tenantId, null, moti.Id, ago(40), AnimalEventKind.Calving, null, null, 1, null, "Healthy heifer calf", worker.Id, worker.DisplayName),
            new AnimalEvent(tenantId, null, kali.Id, ago(270), AnimalEventKind.Breeding, "AI straw, Holstein", "AI", null, ago(270).AddDays(283), null, owner.Id, owner.DisplayName),
            new AnimalEvent(tenantId, null, lali.Id, ago(30), AnimalEventKind.Breeding, "Local bull", "Natural", null, ago(30).AddDays(283), null, owner.Id, owner.DisplayName));

        var bkash = new MoneyAccount(tenantId, null, farmId, "bKash (business)", MoneyAccountKind.MobileBanking, 20000, ago(60));
        var bank = new MoneyAccount(tenantId, null, farmId, "Islami Bank", MoneyAccountKind.Bank, 150000, ago(60));
        var cashBox = new MoneyAccount(tenantId, null, farmId, "Cash in hand", MoneyAccountKind.Cash, 120000, ago(120), isDefault: true);
        db.MoneyAccounts.AddRange(cashBox, bkash, bank);
        db.AccountEntries.AddRange(
            new AccountEntry(tenantId, null, farmId, bank.Id, bkash.Id, ago(25), AccountEntryKind.Transfer, 30000, "Keep some in bKash for small payments", owner.Id, owner.DisplayName),
            new AccountEntry(tenantId, null, farmId, bank.Id, null, ago(14), AccountEntryKind.OwnerIn, 50000, "Owner put in money", owner.Id, owner.DisplayName));

        db.Expenses.Add(new Expense(
            tenantId, null, farmId, ExpenseScope.Cycle, null, null, eidBulls.Id, "Feed", ExpenseNature.Operating, AllocationMethod.Equal, 45000,
            ago(20), ago(20), ago(20), "Mamun Feed Store", "Fattening feed, part on credit", onCredit: 15000, accountId: bank.Id));
        db.SupplierEntries.AddRange(
            new SupplierEntry(tenantId, null, farmId, "Mamun Feed Store", ago(6), SupplierEntryKind.Payment, 5000, bkash.Id, "Part payment", owner.Id, owner.DisplayName),
            new SupplierEntry(tenantId, null, farmId, "Dr. Karim", ago(60), SupplierEntryKind.OpeningBalance, 2500, null, "Owed before using the app", owner.Id, owner.DisplayName));
    }

    private sealed class SeedUser(Guid tenantId) : ICurrentUser
    {
        public bool IsAuthenticated => tenantId != Guid.Empty;
        public Guid UserId => Guid.Empty;
        public Guid TenantId => tenantId;
        public UserRole Role => UserRole.Owner;
    }
}
