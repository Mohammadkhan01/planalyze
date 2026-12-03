using FarmOps.Domain.Common;
using FarmOps.Domain.Enums;

namespace FarmOps.Domain.Entities;

/// <summary>
/// A place money is kept: the cash box, a bank account or a mobile wallet. The balance is the opening balance plus
/// everything recorded since the opening date, never a stored number that can drift.
/// </summary>
public sealed class MoneyAccount : TenantEntity
{
    private MoneyAccount() : base(Guid.Empty) { }

    public MoneyAccount(
        Guid tenantId, Guid? id, Guid farmId, string name, MoneyAccountKind kind, decimal openingBalance, DateOnly openingDate, bool isDefault = false)
        : base(tenantId)
    {
        if (id is { } given) Id = given;
        FarmId = farmId;
        Kind = kind;
        IsDefault = isDefault;
        Update(name, openingBalance, openingDate);
    }

    public Guid FarmId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public MoneyAccountKind Kind { get; private set; }
    public decimal OpeningBalance { get; private set; }
    public DateOnly OpeningDate { get; private set; }

    /// <summary>The cash box. Sales paid on the day, wages and anything with no account named go here.</summary>
    public bool IsDefault { get; private set; }
    public bool IsActive { get; private set; } = true;

    public void Update(string name, decimal openingBalance, DateOnly openingDate)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new DomainException("An account name is required.");
        if (!Money.HasValidScale(openingBalance)) throw new DomainException("Money values can have at most 2 decimal places.");
        Name = name.Trim();
        OpeningBalance = openingBalance;
        OpeningDate = openingDate;
    }

    public void Retire()
    {
        if (IsDefault) throw new DomainException("The cash account cannot be removed.");
        IsActive = false;
    }
}

/// <summary>Money put in or taken out by hand, or moved between two accounts, such as cash deposited in the bank.</summary>
public sealed class AccountEntry : TenantEntity
{
    private AccountEntry() : base(Guid.Empty) { }

    public AccountEntry(
        Guid tenantId, Guid? id, Guid farmId, Guid accountId, Guid? toAccountId, DateOnly date, AccountEntryKind kind, decimal amount,
        string? note, Guid recordedByUserId, string recordedByName) : base(tenantId)
    {
        if (id is { } given) Id = given;
        if (amount <= 0) throw new DomainException("Amount must be greater than zero.");
        if (!Money.HasValidScale(amount)) throw new DomainException("Money values can have at most 2 decimal places.");
        if (kind == AccountEntryKind.Transfer)
        {
            if (toAccountId is null) throw new DomainException("Choose the account the money goes to.");
            if (toAccountId == accountId) throw new DomainException("Choose two different accounts.");
        }
        else if (toAccountId is not null)
        {
            throw new DomainException("Only a transfer has a second account.");
        }

        FarmId = farmId;
        AccountId = accountId;
        ToAccountId = toAccountId;
        EntryDate = date;
        Kind = kind;
        Amount = amount;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        RecordedByUserId = recordedByUserId;
        RecordedByName = recordedByName;
    }

    public Guid FarmId { get; private set; }
    public Guid AccountId { get; private set; }
    public Guid? ToAccountId { get; private set; }
    public DateOnly EntryDate { get; private set; }
    public AccountEntryKind Kind { get; private set; }
    public decimal Amount { get; private set; }
    public string? Note { get; private set; }
    public Guid RecordedByUserId { get; private set; }
    public string RecordedByName { get; private set; } = string.Empty;
}

/// <summary>
/// A payment to a supplier, or what was already owed to them before the app was used. What a supplier is owed from
/// purchases on credit is kept on the expense itself, so a bill is recorded once.
/// </summary>
public sealed class SupplierEntry : TenantEntity
{
    private SupplierEntry() : base(Guid.Empty) { }

    public SupplierEntry(
        Guid tenantId, Guid? id, Guid farmId, string supplier, DateOnly date, SupplierEntryKind kind, decimal amount, Guid? accountId,
        string? note, Guid recordedByUserId, string recordedByName) : base(tenantId)
    {
        if (id is { } given) Id = given;
        if (string.IsNullOrWhiteSpace(supplier)) throw new DomainException("Supplier name is required.");
        if (amount <= 0) throw new DomainException("Amount must be greater than zero.");
        if (!Money.HasValidScale(amount)) throw new DomainException("Money values can have at most 2 decimal places.");
        if (kind == SupplierEntryKind.OpeningBalance && accountId is not null) throw new DomainException("An opening balance is not paid from an account.");

        FarmId = farmId;
        Supplier = supplier.Trim();
        EntryDate = date;
        Kind = kind;
        Amount = amount;
        AccountId = accountId;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        RecordedByUserId = recordedByUserId;
        RecordedByName = recordedByName;
    }

    public Guid FarmId { get; private set; }
    public string Supplier { get; private set; } = string.Empty;
    public DateOnly EntryDate { get; private set; }
    public SupplierEntryKind Kind { get; private set; }
    public decimal Amount { get; private set; }
    public Guid? AccountId { get; private set; }
    public string? Note { get; private set; }
    public Guid RecordedByUserId { get; private set; }
    public string RecordedByName { get; private set; } = string.Empty;
}
