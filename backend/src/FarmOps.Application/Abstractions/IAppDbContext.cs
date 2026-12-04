using Microsoft.EntityFrameworkCore;
using FarmOps.Domain.Entities;

namespace FarmOps.Application.Abstractions;

/// <summary>
/// The DbContext is already a repository and unit of work, so use cases depend on this narrow view of it
/// instead of a generic repository layer. Tenant-owned sets are filtered to the caller's tenant by the implementation.
/// </summary>
public interface IAppDbContext
{
    DbSet<Tenant> Tenants { get; }
    DbSet<User> Users { get; }
    DbSet<Farm> Farms { get; }
    DbSet<ProductionUnit> Units { get; }
    DbSet<ProductionCycle> Cycles { get; }
    DbSet<Expense> Expenses { get; }
    DbSet<Sale> Sales { get; }
    DbSet<RoutineTask> RoutineTasks { get; }
    DbSet<RoutineCompletion> RoutineCompletions { get; }
    DbSet<CollectionEntry> Collections { get; }
    DbSet<BuyerPayment> BuyerPayments { get; }
    DbSet<ExpenseAttachment> ExpenseAttachments { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<LivestockEvent> LivestockEvents { get; }
    DbSet<InventoryItem> InventoryItems { get; }
    DbSet<StockMovement> StockMovements { get; }
    DbSet<Employee> Employees { get; }
    DbSet<AttendanceRecord> Attendance { get; }
    DbSet<WagePayment> WagePayments { get; }
    DbSet<MoneyAccount> MoneyAccounts { get; }
    DbSet<AccountEntry> AccountEntries { get; }
    DbSet<SupplierEntry> SupplierEntries { get; }
    DbSet<Animal> Animals { get; }
    DbSet<AnimalWeight> AnimalWeights { get; }
    DbSet<AnimalMilk> AnimalMilks { get; }
    DbSet<AnimalEvent> AnimalEvents { get; }
    DbSet<NotificationLog> NotificationLogs { get; }
    DbSet<PasskeyCredential> PasskeyCredentials { get; }
    DbSet<PasskeyChallenge> PasskeyChallenges { get; }

    /// <summary>Stops tracking an entity whose insert failed, so the context stays usable.</summary>
    void Detach(object entity);

    Task<int> SaveChangesAsync(CancellationToken ct = default);

    /// <summary>True when a row with this id exists in any tenant. Used to detect id collisions without leaking data.</summary>
    Task<bool> ExistsInAnyTenantAsync<T>(Guid id, CancellationToken ct) where T : class, FarmOps.Domain.Common.ITenantOwned;
}
