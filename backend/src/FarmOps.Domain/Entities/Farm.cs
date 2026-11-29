using FarmOps.Domain.Common;

namespace FarmOps.Domain.Entities;

public sealed class Farm : TenantEntity
{
    private Farm() : base(Guid.Empty) { }

    public Farm(Guid tenantId, string name, string? location) : base(tenantId) => Rename(name, location);

    public string Name { get; private set; } = string.Empty;
    public string? Location { get; private set; }

    public void Rename(string name, string? location)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new DomainException("Farm name is required.");
        Name = name.Trim();
        Location = string.IsNullOrWhiteSpace(location) ? null : location.Trim();
    }
}
