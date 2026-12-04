using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using FarmOps.Api.Infrastructure;
using FarmOps.Application.Features.Notifications;
using FarmOps.Application.Features.Users;

namespace FarmOps.Api.Controllers;

[ApiController]
[Authorize(Policy = Policies.CanManageUsers)]
[Route("api/v1/users")]
[Produces("application/json")]
public sealed class UsersController(IUserService users, INotificationService notifications) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<TeamMemberDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken ct) => Ok(await users.ListAsync(ct));

    /// <summary>Sets a temporary password for a team member. They must choose a new one at next sign-in.</summary>
    [HttpPost("{id:guid}/reset-password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ResetPassword(Guid id, ResetPasswordRequest request, CancellationToken ct) =>
        this.ToActionResult(await users.ResetPasswordAsync(id, request, ct));

    /// <summary>Removes every device a team member signs in on with a face or fingerprint, and signs them out.</summary>
    [HttpDelete("{id:guid}/passkeys")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RemovePasskeys(Guid id, CancellationToken ct) =>
        this.ToActionResult(await users.RemovePasskeysAsync(id, ct));

    /// <summary>Adds a Manager or Worker to the owner's business.</summary>
    [HttpPost]
    [ProducesResponseType<TeamMemberDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(CreateUserRequest request, CancellationToken ct) =>
        this.ToActionResult(await users.CreateAsync(request, ct), u => StatusCode(StatusCodes.Status201Created, u));

    /// <summary>Sets where a team member's daily summary is sent, for example a worker who has no login on their phone.</summary>
    [HttpPut("{id:guid}/notifications")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> SetNotifications(Guid id, NotificationSettingsRequest request, CancellationToken ct) =>
        this.ToActionResult(await notifications.UpdateMemberAsync(id, request, ct));
}
