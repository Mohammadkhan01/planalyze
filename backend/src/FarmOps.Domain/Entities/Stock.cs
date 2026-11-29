using FarmOps.Domain.Common;
using FarmOps.Domain.Enums;

namespace FarmOps.Domain.Entities;

public sealed class InventoryItem : TenantEntity
{
    private InventoryItem() : base(Guid.Empty) { }

    public InventoryItem(Guid tenantId, Guid? id, Guid farmId, string name, StockCategory category, string unit, decimal reorderLevel) : base(tenantId)
    {
        if (id is { } given) Id = given;
        FarmId = farmId;
        Update(name, category, unit, reorderLevel);
    }

    public Guid FarmId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public StockCategory Category { get; private set; }
    public string Unit { get; private set; } = string.Empty;

    /// <summary>Warn when the balance falls to this level or below. Zero means no warning.</summary>
    public decimal ReorderLevel { get; private set; }
    public bool IsActive { get; private set; } = true;

    public void Update(string name, StockCategory category, string unit, decimal reorderLevel)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new DomainException("Item name is required.");
        if (string.IsNullOrWhiteSpace(unit)) throw new DomainException("Unit is required.");
        if (reorderLevel < 0) throw new DomainException("The reorder level cannot be negative.");
        Name = name.Trim();
        Category = category;
        Unit = unit.Trim();
        ReorderLevel = reorderLevel;
    }

    public void Retire() => IsActive = false;
}

/// <summary>Stock coming in, being used, or corrected. The balance is the sum of these, never a stored number that can drift.</summary>
public sealed class StockMovement : TenantEntity
{
    private StockMovement() : base(Guid.Empty) { }

    public StockMovement(
        Guid tenantId, Guid? id, Guid itemId, DateOnly date, StockMovementKind kind, decimal quantity, decimal? totalCost,
        Guid? cycleId, string? note, Guid recordedByUserId, string recordedByName) : base(tenantId)
    {
        if (id is { } given) Id = given;
        if (quantity == 0) throw new DomainException("The quantity cannot be zero.");
        if (kind != StockMovementKind.Adjust && quantity < 0) throw new DomainException("The quantity must be greater than zero.");
        if (totalCost is < 0) throw new DomainException("The cost cannot be negative.");
        if (totalCost is { } c && !Money.HasValidScale(c)) throw new DomainException("Money values can have at most 2 decimal places.");

        ItemId = itemId;
        MovementDate = date;
        Kind = kind;
        Quantity = quantity;
        TotalCost = kind == StockMovementKind.In ? totalCost : null;
        CycleId = kind == StockMovementKind.Use ? cycleId : null;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        RecordedByUserId = recordedByUserId;
        RecordedByName = recordedByName;
    }

    public Guid ItemId { get; private set; }
    public DateOnly MovementDate { get; private set; }
    public StockMovementKind Kind { get; private set; }

    /// <summary>Always positive for In and Use. Signed for Adjust.</summary>
    public decimal Quantity { get; private set; }
    public decimal? TotalCost { get; private set; }
    public Guid? CycleId { get; private set; }
    public string? Note { get; private set; }
    public Guid RecordedByUserId { get; private set; }
    public string RecordedByName { get; private set; } = string.Empty;

    /// <summary>The expense booked when a purchase was recorded with its cost.</summary>
    public Guid? ExpenseId { get; private set; }

    public decimal Delta => Kind == StockMovementKind.Use ? -Quantity : Quantity;

    public void LinkExpense(Guid expenseId) => ExpenseId = expenseId;
}
