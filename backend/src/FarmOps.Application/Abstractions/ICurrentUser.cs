using FarmOps.Domain.Enums;

namespace FarmOps.Application.Abstractions;

public interface ICurrentUser
{
    bool IsAuthenticated { get; }

    /// <summary>Throws when there is no authenticated user.</summary>
    Guid UserId { get; }

    /// <summary>Throws when there is no authenticated user.</summary>
    Guid TenantId { get; }

    UserRole Role { get; }
}
