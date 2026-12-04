using Microsoft.EntityFrameworkCore;
using FarmOps.Application.Abstractions;
using FarmOps.Domain.Common;
using FarmOps.Domain.Entities;

namespace FarmOps.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options, ICurrentUser currentUser)
    : DbContext(options), IAppDbContext
{
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Farm> Farms => Set<Farm>();
    public DbSet<ProductionUnit> Units => Set<ProductionUnit>();
    public DbSet<ProductionCycle> Cycles => Set<ProductionCycle>();
    public DbSet<Expense> Expenses => Set<Expense>();
    public DbSet<Sale> Sales => Set<Sale>();
    public DbSet<RoutineTask> RoutineTasks => Set<RoutineTask>();
    public DbSet<RoutineCompletion> RoutineCompletions => Set<RoutineCompletion>();
    public DbSet<CollectionEntry> Collections => Set<CollectionEntry>();
    public DbSet<BuyerPayment> BuyerPayments => Set<BuyerPayment>();
    public DbSet<ExpenseAttachment> ExpenseAttachments => Set<ExpenseAttachment>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<LivestockEvent> LivestockEvents => Set<LivestockEvent>();
    public DbSet<InventoryItem> InventoryItems => Set<InventoryItem>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<AttendanceRecord> Attendance => Set<AttendanceRecord>();
    public DbSet<WagePayment> WagePayments => Set<WagePayment>();
    public DbSet<MoneyAccount> MoneyAccounts => Set<MoneyAccount>();
    public DbSet<AccountEntry> AccountEntries => Set<AccountEntry>();
    public DbSet<SupplierEntry> SupplierEntries => Set<SupplierEntry>();
    public DbSet<Animal> Animals => Set<Animal>();
    public DbSet<AnimalWeight> AnimalWeights => Set<AnimalWeight>();
    public DbSet<AnimalMilk> AnimalMilks => Set<AnimalMilk>();
    public DbSet<AnimalEvent> AnimalEvents => Set<AnimalEvent>();
    public DbSet<NotificationLog> NotificationLogs => Set<NotificationLog>();
    public DbSet<PasskeyCredential> PasskeyCredentials => Set<PasskeyCredential>();
    public DbSet<PasskeyChallenge> PasskeyChallenges => Set<PasskeyChallenge>();

    // Evaluated per context instance. With no authenticated user it is Guid.Empty, which matches no row,
    // so a missing tenant can only ever hide data, never expose it.
    internal Guid TenantScope => CurrentTenantId;

    private Guid CurrentTenantId => currentUser.IsAuthenticated ? currentUser.TenantId : Guid.Empty;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        modelBuilder.Entity<Farm>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        modelBuilder.Entity<ProductionUnit>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        modelBuilder.Entity<ProductionCycle>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        modelBuilder.Entity<Expense>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        modelBuilder.Entity<Sale>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        modelBuilder.Entity<RoutineTask>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        modelBuilder.Entity<RoutineCompletion>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        modelBuilder.Entity<CollectionEntry>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        modelBuilder.Entity<BuyerPayment>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        modelBuilder.Entity<ExpenseAttachment>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        modelBuilder.Entity<LivestockEvent>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        modelBuilder.Entity<InventoryItem>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        modelBuilder.Entity<StockMovement>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        modelBuilder.Entity<Employee>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        modelBuilder.Entity<AttendanceRecord>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        modelBuilder.Entity<WagePayment>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        modelBuilder.Entity<MoneyAccount>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        modelBuilder.Entity<AccountEntry>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        modelBuilder.Entity<SupplierEntry>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        modelBuilder.Entity<Animal>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        modelBuilder.Entity<AnimalWeight>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        modelBuilder.Entity<AnimalMilk>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        modelBuilder.Entity<AnimalEvent>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
        modelBuilder.Entity<NotificationLog>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        EnsureWritesStayInTenant();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        EnsureWritesStayInTenant();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public void Detach(object entity) => Entry(entity).State = EntityState.Detached;

    /// <summary>
    /// Asks across every business, for a client-made id that might already belong to someone else. It runs on its own
    /// context with no tenant, so database row-level security (which would hide the other business's row) lets it through.
    /// It answers only yes or no and never returns the row.
    /// </summary>
    public async Task<bool> ExistsInAnyTenantAsync<T>(Guid id, CancellationToken ct) where T : class, ITenantOwned
    {
        await using var system = new AppDbContext(options, NoUser.Instance);
        return await system.Set<T>().IgnoreQueryFilters().AnyAsync(e => EF.Property<Guid>(e, "Id") == id, ct);
    }

    private sealed class NoUser : ICurrentUser
    {
        public static readonly NoUser Instance = new();
        public bool IsAuthenticated => false;
        public Guid UserId => Guid.Empty;
        public Guid TenantId => Guid.Empty;
        public Domain.Enums.UserRole Role => Domain.Enums.UserRole.Worker;
    }

    /// <summary>Defence in depth: a tenant-owned row can only be inserted for the caller's own tenant.</summary>
    private void EnsureWritesStayInTenant()
    {
        var tenantId = CurrentTenantId;
        foreach (var entry in ChangeTracker.Entries<ITenantOwned>())
        {
            if (entry.State == EntityState.Added && entry.Entity.TenantId != tenantId)
                throw new InvalidOperationException("Attempted to write a row for a different tenant.");
        }
    }
}
