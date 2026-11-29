using FarmOps.Domain.Common;
using FarmOps.Domain.Enums;

namespace FarmOps.Domain.Entities;

public sealed class ProductionCycle : TenantEntity
{
    private ProductionCycle() : base(Guid.Empty) { }

    public ProductionCycle(
        Guid tenantId, Guid farmId, Guid unitId, EnterpriseType enterprise, string name,
        DateOnly startDate, decimal? headCount) : base(tenantId)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new DomainException("Cycle name is required.");
        if (headCount is <= 0) throw new DomainException("Head count must be greater than zero.");

        FarmId = farmId;
        UnitId = unitId;
        Enterprise = enterprise;
        Name = name.Trim();
        StartDate = startDate;
        HeadCount = headCount;
    }

    public Guid FarmId { get; private set; }
    public Guid UnitId { get; private set; }
    public EnterpriseType Enterprise { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public CycleStatus Status { get; private set; } = CycleStatus.Active;
    public DateOnly StartDate { get; private set; }
    public DateOnly? EndDate { get; private set; }

    /// <summary>Animals, birds or fish stocked. Weight for the head-count allocation strategy.</summary>
    public decimal? HeadCount { get; private set; }

    public void Close(DateOnly endDate)
    {
        if (Status == CycleStatus.Closed) throw new DomainException("The cycle is already closed.");
        if (endDate < StartDate) throw new DomainException("End date cannot be before the start date.");
        EndDate = endDate;
        Status = CycleStatus.Closed;
    }

    public bool IsActiveOn(DateOnly day) => day >= StartDate && (EndDate is null || day <= EndDate);
}
