namespace FarmOps.Domain.Common;

public abstract class Entity
{
    public Guid Id { get; protected set; } = Guid.CreateVersion7();
    public DateTime CreatedAtUtc { get; protected set; } = DateTime.UtcNow;
}

/// <summary>Marker for rows that belong to exactly one tenant. The data layer filters and guards on it.</summary>
public interface ITenantOwned
{
    Guid TenantId { get; }
}

public abstract class TenantEntity(Guid tenantId) : Entity, ITenantOwned
{
    public Guid TenantId { get; protected set; } = tenantId;
}
