using FarmOps.Domain.Common;
using FarmOps.Domain.Enums;

namespace FarmOps.Domain.Entities;

/// <summary>A physical production place: pond, shed, herd, plot or pen.</summary>
public sealed class ProductionUnit : TenantEntity
{
    private ProductionUnit() : base(Guid.Empty) { }

    public ProductionUnit(Guid tenantId, Guid farmId, string name, UnitType type, decimal? area) : base(tenantId)
    {
        FarmId = farmId;
        Update(name, type, area);
    }

    public Guid FarmId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public UnitType Type { get; private set; }

    /// <summary>Size in any consistent unit (e.g. decimals). Used by the area allocation strategy.</summary>
    public decimal? Area { get; private set; }

    public DateTime? ArchivedAtUtc { get; private set; }

    public void Update(string name, UnitType type, decimal? area)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new DomainException("Unit name is required.");
        if (area is <= 0) throw new DomainException("Area must be greater than zero.");
        Name = name.Trim();
        Type = type;
        Area = area;
    }

    public void Archive() => ArchivedAtUtc ??= DateTime.UtcNow;
}
