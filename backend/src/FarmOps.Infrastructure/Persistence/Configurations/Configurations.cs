using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using FarmOps.Domain.Entities;

namespace FarmOps.Infrastructure.Persistence.Configurations;

internal sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> b)
    {
        b.ToTable("Tenants");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Name).HasMaxLength(120).IsRequired();
    }
}

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> b)
    {
        b.ToTable("Users");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Email).HasMaxLength(254).IsRequired();
        b.Property(x => x.DisplayName).HasMaxLength(100).IsRequired();
        b.Property(x => x.PasswordHash).HasMaxLength(512).IsRequired();
        b.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Phone).HasMaxLength(20);
        b.Property(x => x.AlertChannel).HasConversion<string>().HasMaxLength(10).HasDefaultValue(FarmOps.Domain.Enums.AlertChannel.None);
        b.Property(x => x.AlertLanguage).HasMaxLength(2).HasDefaultValue("en");
        b.HasIndex(x => x.Email).IsUnique();
        b.HasIndex(x => x.TenantId);
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class FarmConfiguration : IEntityTypeConfiguration<Farm>
{
    public void Configure(EntityTypeBuilder<Farm> b)
    {
        b.ToTable("Farms");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Name).HasMaxLength(120).IsRequired();
        b.Property(x => x.Location).HasMaxLength(200);
        b.HasIndex(x => x.TenantId);
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ProductionUnitConfiguration : IEntityTypeConfiguration<ProductionUnit>
{
    public void Configure(EntityTypeBuilder<ProductionUnit> b)
    {
        b.ToTable("Units");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Area).HasPrecision(12, 3);
        b.HasIndex(x => new { x.TenantId, x.FarmId });
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Farm>().WithMany().HasForeignKey(x => x.FarmId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ProductionCycleConfiguration : IEntityTypeConfiguration<ProductionCycle>
{
    public void Configure(EntityTypeBuilder<ProductionCycle> b)
    {
        b.ToTable("Cycles");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Name).HasMaxLength(120).IsRequired();
        b.Property(x => x.Enterprise).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.HeadCount).HasPrecision(12, 3);
        b.Property(x => x.ExpectedRevenue).HasPrecision(14, 2);

        b.HasIndex(x => new { x.TenantId, x.FarmId, x.Status });

        // One active cycle per unit per enterprise type, enforced by the database as well as the service.
        b.HasIndex(x => new { x.TenantId, x.UnitId, x.Enterprise })
            .IsUnique()
            .HasFilter("[Status] = 'Active'");

        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Farm>().WithMany().HasForeignKey(x => x.FarmId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProductionUnit>().WithMany().HasForeignKey(x => x.UnitId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ExpenseConfiguration : IEntityTypeConfiguration<Expense>
{
    public void Configure(EntityTypeBuilder<Expense> b)
    {
        b.ToTable("Expenses", t => t.HasCheckConstraint("CK_Expenses_Coverage", "[CoverageEnd] >= [CoverageStart]"));
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Scope).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Enterprise).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Nature).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Method).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Category).HasMaxLength(40).IsRequired();
        b.Property(x => x.Amount).HasPrecision(14, 2);
        b.Property(x => x.Vendor).HasMaxLength(120);
        b.Property(x => x.Note).HasMaxLength(500);
        b.Property(x => x.OnCredit).HasPrecision(14, 2).HasDefaultValue(0m);

        b.HasIndex(x => new { x.TenantId, x.FarmId, x.ExpenseDate });
        b.HasIndex(x => new { x.TenantId, x.FarmId, x.Vendor });
        b.HasOne<MoneyAccount>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.FarmId, x.CoverageStart, x.CoverageEnd });

        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Farm>().WithMany().HasForeignKey(x => x.FarmId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProductionUnit>().WithMany().HasForeignKey(x => x.UnitId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProductionCycle>().WithMany().HasForeignKey(x => x.CycleId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Expense>().WithMany().HasForeignKey(x => x.AdjustsId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SaleConfiguration : IEntityTypeConfiguration<Sale>
{
    public void Configure(EntityTypeBuilder<Sale> b)
    {
        b.ToTable("Sales");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Product).HasMaxLength(80).IsRequired();
        b.Property(x => x.QuantityUnit).HasMaxLength(20).IsRequired();
        b.Property(x => x.Quantity).HasPrecision(12, 3);
        b.Property(x => x.Rate).HasPrecision(14, 2);
        b.Property(x => x.Amount).HasPrecision(14, 2);
        b.Property(x => x.PaidAmount).HasPrecision(14, 2);
        b.Property(x => x.Buyer).HasMaxLength(120);
        b.Ignore(x => x.Due);

        b.HasIndex(x => new { x.TenantId, x.CycleId, x.SaleDate });
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProductionCycle>().WithMany().HasForeignKey(x => x.CycleId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class RoutineTaskConfiguration : IEntityTypeConfiguration<RoutineTask>
{
    public void Configure(EntityTypeBuilder<RoutineTask> b)
    {
        b.ToTable("RoutineTasks");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Title).HasMaxLength(120).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.FarmId, x.IsActive });
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Farm>().WithMany().HasForeignKey(x => x.FarmId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class RoutineCompletionConfiguration : IEntityTypeConfiguration<RoutineCompletion>
{
    public void Configure(EntityTypeBuilder<RoutineCompletion> b)
    {
        b.ToTable("RoutineCompletions");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.CompletedByName).HasMaxLength(100).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.TaskId, x.Date }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.Date });
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<RoutineTask>().WithMany().HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CollectionEntryConfiguration : IEntityTypeConfiguration<CollectionEntry>
{
    public void Configure(EntityTypeBuilder<CollectionEntry> b)
    {
        b.ToTable("Collections");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Product).HasMaxLength(80).IsRequired();
        b.Property(x => x.Unit).HasMaxLength(20).IsRequired();
        b.Property(x => x.Quantity).HasPrecision(12, 3);
        b.Property(x => x.Note).HasMaxLength(300);
        b.Property(x => x.RecordedByName).HasMaxLength(100).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.FarmId, x.EntryDate });
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Farm>().WithMany().HasForeignKey(x => x.FarmId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProductionCycle>().WithMany().HasForeignKey(x => x.CycleId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Sale>().WithMany().HasForeignKey(x => x.SaleId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class BuyerPaymentConfiguration : IEntityTypeConfiguration<BuyerPayment>
{
    public void Configure(EntityTypeBuilder<BuyerPayment> b)
    {
        b.ToTable("BuyerPayments");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Buyer).HasMaxLength(120).IsRequired();
        b.Property(x => x.Amount).HasPrecision(14, 2);
        b.Property(x => x.Note).HasMaxLength(300);
        b.Property(x => x.RecordedByName).HasMaxLength(100).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.FarmId, x.Buyer });
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Farm>().WithMany().HasForeignKey(x => x.FarmId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<MoneyAccount>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ExpenseAttachmentConfiguration : IEntityTypeConfiguration<ExpenseAttachment>
{
    public void Configure(EntityTypeBuilder<ExpenseAttachment> b)
    {
        b.ToTable("ExpenseAttachments");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.FileName).HasMaxLength(120).IsRequired();
        b.Property(x => x.ContentType).HasMaxLength(60).IsRequired();
        b.Property(x => x.UploadedByName).HasMaxLength(100).IsRequired();
        b.Property(x => x.StorageKey).HasMaxLength(200);
        b.HasIndex(x => new { x.TenantId, x.ExpenseId });
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Expense>().WithMany().HasForeignKey(x => x.ExpenseId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> b)
    {
        b.ToTable("RefreshTokens");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
        b.HasIndex(x => x.TokenHash).IsUnique();
        b.HasIndex(x => x.UserId);
        b.HasIndex(x => x.FamilyId);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class PasskeyCredentialConfiguration : IEntityTypeConfiguration<PasskeyCredential>
{
    public void Configure(EntityTypeBuilder<PasskeyCredential> b)
    {
        b.ToTable("PasskeyCredentials");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.CredentialId).HasMaxLength(512).IsRequired();
        b.HasIndex(x => x.CredentialId).IsUnique();
        b.Property(x => x.PublicKey).HasMaxLength(1024).IsRequired();
        b.Property(x => x.UserHandle).HasMaxLength(64).IsRequired();
        b.Property(x => x.Label).HasMaxLength(120).IsRequired();
        b.HasIndex(x => x.UserId);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class PasskeyChallengeConfiguration : IEntityTypeConfiguration<PasskeyChallenge>
{
    public void Configure(EntityTypeBuilder<PasskeyChallenge> b)
    {
        b.ToTable("PasskeyChallenges");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.OptionsJson).HasMaxLength(4000).IsRequired();
        b.HasIndex(x => x.ExpiresAtUtc);
    }
}

internal sealed class LivestockEventConfiguration : IEntityTypeConfiguration<LivestockEvent>
{
    public void Configure(EntityTypeBuilder<LivestockEvent> b)
    {
        b.ToTable("LivestockEvents");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Note).HasMaxLength(300);
        b.Property(x => x.RecordedByName).HasMaxLength(100).IsRequired();
        b.Ignore(x => x.Delta);
        b.HasIndex(x => new { x.TenantId, x.CycleId, x.EventDate });
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProductionCycle>().WithMany().HasForeignKey(x => x.CycleId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class InventoryItemConfiguration : IEntityTypeConfiguration<InventoryItem>
{
    public void Configure(EntityTypeBuilder<InventoryItem> b)
    {
        b.ToTable("InventoryItems");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Name).HasMaxLength(80).IsRequired();
        b.Property(x => x.Unit).HasMaxLength(20).IsRequired();
        b.Property(x => x.Category).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.ReorderLevel).HasPrecision(14, 3);
        b.HasIndex(x => new { x.TenantId, x.FarmId });
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Farm>().WithMany().HasForeignKey(x => x.FarmId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> b)
    {
        b.ToTable("StockMovements");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.Quantity).HasPrecision(14, 3);
        b.Property(x => x.TotalCost).HasPrecision(14, 2);
        b.Property(x => x.Note).HasMaxLength(300);
        b.Property(x => x.RecordedByName).HasMaxLength(100).IsRequired();
        b.Ignore(x => x.Delta);
        b.HasIndex(x => new { x.TenantId, x.ItemId, x.MovementDate });
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<InventoryItem>().WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class EmployeeConfiguration : IEntityTypeConfiguration<Employee>
{
    public void Configure(EntityTypeBuilder<Employee> b)
    {
        b.ToTable("Employees");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.Phone).HasMaxLength(30);
        b.Property(x => x.DailyWage).HasPrecision(14, 2);
        b.HasIndex(x => new { x.TenantId, x.FarmId });
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Farm>().WithMany().HasForeignKey(x => x.FarmId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AttendanceRecordConfiguration : IEntityTypeConfiguration<AttendanceRecord>
{
    public void Configure(EntityTypeBuilder<AttendanceRecord> b)
    {
        b.ToTable("Attendance");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.WageRate).HasPrecision(14, 2);
        b.Ignore(x => x.Earned);
        b.HasIndex(x => new { x.TenantId, x.EmployeeId, x.Date }).IsUnique();
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class WagePaymentConfiguration : IEntityTypeConfiguration<WagePayment>
{
    public void Configure(EntityTypeBuilder<WagePayment> b)
    {
        b.ToTable("WagePayments");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.Amount).HasPrecision(14, 2);
        b.Property(x => x.Note).HasMaxLength(300);
        b.HasIndex(x => new { x.TenantId, x.EmployeeId, x.PaymentDate });
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MoneyAccountConfiguration : IEntityTypeConfiguration<MoneyAccount>
{
    public void Configure(EntityTypeBuilder<MoneyAccount> b)
    {
        b.ToTable("MoneyAccounts");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Name).HasMaxLength(80).IsRequired();
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.OpeningBalance).HasPrecision(14, 2);
        b.HasIndex(x => new { x.TenantId, x.FarmId });

        // One cash box per farm, enforced by the database as well as the service.
        b.HasIndex(x => new { x.TenantId, x.FarmId, x.IsDefault }).IsUnique().HasFilter("[IsDefault] = 1");
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Farm>().WithMany().HasForeignKey(x => x.FarmId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AccountEntryConfiguration : IEntityTypeConfiguration<AccountEntry>
{
    public void Configure(EntityTypeBuilder<AccountEntry> b)
    {
        b.ToTable("AccountEntries");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Amount).HasPrecision(14, 2);
        b.Property(x => x.Note).HasMaxLength(300);
        b.Property(x => x.RecordedByName).HasMaxLength(100).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.FarmId, x.EntryDate });
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Farm>().WithMany().HasForeignKey(x => x.FarmId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<MoneyAccount>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<MoneyAccount>().WithMany().HasForeignKey(x => x.ToAccountId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SupplierEntryConfiguration : IEntityTypeConfiguration<SupplierEntry>
{
    public void Configure(EntityTypeBuilder<SupplierEntry> b)
    {
        b.ToTable("SupplierEntries");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Supplier).HasMaxLength(120).IsRequired();
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Amount).HasPrecision(14, 2);
        b.Property(x => x.Note).HasMaxLength(300);
        b.Property(x => x.RecordedByName).HasMaxLength(100).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.FarmId, x.Supplier });
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Farm>().WithMany().HasForeignKey(x => x.FarmId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<MoneyAccount>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AnimalConfiguration : IEntityTypeConfiguration<Animal>
{
    public void Configure(EntityTypeBuilder<Animal> b)
    {
        b.ToTable("Animals");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Species).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Sex).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.Purpose).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.Tag).HasMaxLength(30).IsRequired();
        b.Property(x => x.Name).HasMaxLength(60);
        b.Property(x => x.Breed).HasMaxLength(60);
        b.Property(x => x.SireText).HasMaxLength(80);
        b.Property(x => x.DamText).HasMaxLength(80);
        b.Property(x => x.Note).HasMaxLength(300);
        b.Property(x => x.PurchasePrice).HasPrecision(14, 2);
        b.Property(x => x.TargetPrice).HasPrecision(14, 2);
        b.Property(x => x.ExitPrice).HasPrecision(14, 2);
        b.HasIndex(x => new { x.TenantId, x.FarmId, x.Status });
        b.HasIndex(x => new { x.TenantId, x.FarmId, x.Tag });
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Farm>().WithMany().HasForeignKey(x => x.FarmId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProductionCycle>().WithMany().HasForeignKey(x => x.CycleId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Animal>().WithMany().HasForeignKey(x => x.SireId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Animal>().WithMany().HasForeignKey(x => x.DamId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AnimalWeightConfiguration : IEntityTypeConfiguration<AnimalWeight>
{
    public void Configure(EntityTypeBuilder<AnimalWeight> b)
    {
        b.ToTable("AnimalWeights");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Kg).HasPrecision(7, 2);
        b.Property(x => x.Note).HasMaxLength(200);
        b.Property(x => x.RecordedByName).HasMaxLength(100).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.AnimalId, x.WeighDate });
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Animal>().WithMany().HasForeignKey(x => x.AnimalId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AnimalMilkConfiguration : IEntityTypeConfiguration<AnimalMilk>
{
    public void Configure(EntityTypeBuilder<AnimalMilk> b)
    {
        b.ToTable("AnimalMilk");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Session).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.Litres).HasPrecision(6, 2);
        b.Property(x => x.RecordedByName).HasMaxLength(100).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.AnimalId, x.MilkDate, x.Session }).IsUnique();
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Animal>().WithMany().HasForeignKey(x => x.AnimalId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AnimalEventConfiguration : IEntityTypeConfiguration<AnimalEvent>
{
    public void Configure(EntityTypeBuilder<AnimalEvent> b)
    {
        b.ToTable("AnimalEvents");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Detail).HasMaxLength(100);
        b.Property(x => x.Method).HasMaxLength(30);
        b.Property(x => x.Note).HasMaxLength(300);
        b.Property(x => x.RecordedByName).HasMaxLength(100).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.AnimalId, x.EventDate });
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Animal>().WithMany().HasForeignKey(x => x.AnimalId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class NotificationLogConfiguration : IEntityTypeConfiguration<NotificationLog>
{
    public void Configure(EntityTypeBuilder<NotificationLog> b)
    {
        b.ToTable("NotificationLogs");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Kind).HasMaxLength(20).IsRequired();
        b.Property(x => x.Channel).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.Detail).HasMaxLength(300);
        b.HasIndex(x => new { x.TenantId, x.UserId, x.Date, x.Kind });

        // One daily summary per person per day, enforced by the database so two running copies cannot both send it.
        b.HasIndex(x => new { x.UserId, x.Date }).IsUnique().HasFilter("[Kind] = 'digest'");
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
