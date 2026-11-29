using FarmOps.Domain.Common;
using FarmOps.Domain.Enums;

namespace FarmOps.Domain.Entities;

/// <summary>
/// What a worker collected on a day: eggs, milk, vegetables and so on. When it was handed to a buyer the entry points at the
/// sale that carries the money, so quantities and revenue are recorded once.
/// </summary>
public sealed class CollectionEntry : TenantEntity
{
    private CollectionEntry() : base(Guid.Empty) { }

    public CollectionEntry(
        Guid tenantId, Guid? id, Guid farmId, Guid? cycleId, DateOnly date, CollectionKind kind, string product,
        decimal quantity, string unit, string? note, Guid recordedByUserId, string recordedByName) : base(tenantId)
    {
        if (id is { } given) Id = given;
        if (string.IsNullOrWhiteSpace(product)) throw new DomainException("A name is required.");
        if (string.IsNullOrWhiteSpace(unit)) throw new DomainException("A unit is required.");
        if (quantity <= 0) throw new DomainException("Quantity must be greater than zero.");
        if (decimal.Round(quantity, 3) != quantity) throw new DomainException("Quantity can have at most 3 decimal places.");

        FarmId = farmId;
        CycleId = cycleId;
        EntryDate = date;
        Kind = kind;
        Product = product.Trim();
        Quantity = quantity;
        Unit = unit.Trim();
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        RecordedByUserId = recordedByUserId;
        RecordedByName = recordedByName;
    }

    public Guid FarmId { get; private set; }
    public Guid? CycleId { get; private set; }
    public DateOnly EntryDate { get; private set; }
    public CollectionKind Kind { get; private set; }
    public string Product { get; private set; } = string.Empty;
    public decimal Quantity { get; private set; }
    public string Unit { get; private set; } = string.Empty;
    public string? Note { get; private set; }
    public Guid RecordedByUserId { get; private set; }
    public string RecordedByName { get; private set; } = string.Empty;
    public Guid? SaleId { get; private set; }

    public void LinkSale(Guid saleId) => SaleId = saleId;
}
