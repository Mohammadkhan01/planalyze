using FarmOps.Domain.Common;
using FarmOps.Domain.Enums;

namespace FarmOps.Domain.Entities;

/// <summary>A birth, purchase, death, sale or loss of animals, birds or fish in a cycle. Append-only, so the head count can always be explained.</summary>
public sealed class LivestockEvent : TenantEntity
{
    private LivestockEvent() : base(Guid.Empty) { }

    public LivestockEvent(
        Guid tenantId, Guid? id, Guid cycleId, DateOnly date, LivestockEventKind kind, int count, string? note,
        Guid recordedByUserId, string recordedByName) : base(tenantId)
    {
        if (id is { } given) Id = given;
        if (count <= 0) throw new DomainException("The number of animals must be greater than zero.");

        CycleId = cycleId;
        EventDate = date;
        Kind = kind;
        Count = count;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        RecordedByUserId = recordedByUserId;
        RecordedByName = recordedByName;
    }

    public Guid CycleId { get; private set; }
    public DateOnly EventDate { get; private set; }
    public LivestockEventKind Kind { get; private set; }
    public int Count { get; private set; }
    public string? Note { get; private set; }
    public Guid RecordedByUserId { get; private set; }
    public string RecordedByName { get; private set; } = string.Empty;

    /// <summary>The sale created when animals were sold with a price.</summary>
    public Guid? SaleId { get; private set; }

    public int Delta => Kind is LivestockEventKind.Birth or LivestockEventKind.Purchase ? Count : -Count;

    public void LinkSale(Guid saleId) => SaleId = saleId;
}
