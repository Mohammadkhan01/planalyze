using Microsoft.AspNetCore.Mvc;
using FarmOps.Api.Infrastructure;
using FarmOps.Application.Features.Alerts;

namespace FarmOps.Api.Controllers;

[ApiController]
[Route("api/v1/alerts")]
[Produces("application/json")]
public sealed class AlertsController(IAlertService alerts) : ControllerBase
{
    /// <summary>
    /// What needs attention now: missed routine jobs, low stock, livestock deaths, and for owners and managers overdue
    /// cycles, buyers who owe money and unpaid wages. Workers only get the first three.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<AlertDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] Guid farmId, CancellationToken ct) =>
        this.ToActionResult(await alerts.ListAsync(farmId, ct));
}
