using FarmOps.Domain.Common;

namespace FarmOps.Domain.Entities;

public sealed class Tenant : Entity
{
    private Tenant() { }

    public Tenant(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new DomainException("Business name is required.");
        Name = name.Trim();
    }

    public string Name { get; private set; } = string.Empty;
}
