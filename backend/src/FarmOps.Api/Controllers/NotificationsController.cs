using Microsoft.AspNetCore.Mvc;
using FarmOps.Api.Infrastructure;
using FarmOps.Application.Features.Notifications;

namespace FarmOps.Api.Controllers;

[ApiController]
[Route("api/v1/notifications")]
[Produces("application/json")]
public sealed class NotificationsController(INotificationService notifications) : ControllerBase
{
    /// <summary>Your own phone number and how you want the daily summary sent, with the latest messages.</summary>
    [HttpGet("settings")]
    [ProducesResponseType<NotificationSettingsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(CancellationToken ct) => this.ToActionResult(await notifications.GetAsync(ct));

    [HttpPut("settings")]
    [ProducesResponseType<NotificationSettingsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Update(NotificationSettingsRequest request, CancellationToken ct) =>
        this.ToActionResult(await notifications.UpdateAsync(request, ct));

    /// <summary>Sends a short test message to your saved number, at most five a day.</summary>
    [HttpPost("test")]
    [ProducesResponseType<NotificationHistoryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Test(CancellationToken ct) => this.ToActionResult(await notifications.SendTestAsync(ct));
}
