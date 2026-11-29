using System.Security.Claims;
using FarmOps.Application.Abstractions;
using FarmOps.Domain.Enums;

namespace FarmOps.Api.Infrastructure;

internal sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public bool IsAuthenticated =>
        Principal?.Identity?.IsAuthenticated == true && Guid.TryParse(Principal.FindFirstValue("tenant_id"), out _);

    public Guid UserId => ReadGuid("sub");

    public Guid TenantId => ReadGuid("tenant_id");

    public UserRole Role =>
        Enum.TryParse<UserRole>(Principal?.FindFirstValue("role"), out var role) ? role : UserRole.Worker;

    private Guid ReadGuid(string claim) =>
        Guid.TryParse(Principal?.FindFirstValue(claim), out var id)
            ? id
            : throw new InvalidOperationException("No authenticated user in the current context.");
}
