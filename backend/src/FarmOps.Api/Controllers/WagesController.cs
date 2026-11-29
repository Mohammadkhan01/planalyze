using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using FarmOps.Api.Infrastructure;
using FarmOps.Application.Features.Wages;

namespace FarmOps.Api.Controllers;

/// <summary>Worker pay is money, so everything here is for the owner and managers.</summary>
[ApiController]
[Authorize(Policy = Policies.CanViewFinance)]
[Route("api/v1/wages")]
[Produces("application/json")]
public sealed class WagesController(IWageService wages) : ControllerBase
{
    [HttpGet("employees")]
    [ProducesResponseType<IReadOnlyList<EmployeeDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] Guid farmId, CancellationToken ct) =>
        this.ToActionResult(await wages.ListAsync(farmId, ct));

    [HttpPost("employees")]
    [ProducesResponseType<EmployeeDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(EmployeeRequest request, CancellationToken ct) =>
        this.ToActionResult(await wages.CreateAsync(request, ct), e => StatusCode(StatusCodes.Status201Created, e));

    [HttpPut("employees/{id:guid}")]
    public async Task<IActionResult> Update(Guid id, EmployeeUpdateRequest request, CancellationToken ct) =>
        this.ToActionResult(await wages.UpdateAsync(id, request, ct));

    [HttpDelete("employees/{id:guid}")]
    public async Task<IActionResult> Retire(Guid id, CancellationToken ct) =>
        this.ToActionResult(await wages.RetireAsync(id, ct));

    /// <summary>The day's attendance sheet: every active employee and whether they are marked.</summary>
    [HttpGet("attendance")]
    [ProducesResponseType<IReadOnlyList<AttendanceRowDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Sheet([FromQuery] Guid farmId, [FromQuery] DateOnly date, CancellationToken ct) =>
        this.ToActionResult(await wages.SheetAsync(farmId, date, ct));

    [HttpPut("attendance")]
    [ProducesResponseType<AttendanceRowDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetAttendance(SetAttendanceRequest request, CancellationToken ct) =>
        this.ToActionResult(await wages.SetAttendanceAsync(request, ct));

    /// <summary>Records salary or an advance. By default it is also booked as a Labor expense on the day it is paid.</summary>
    [HttpPost("payments")]
    [ProducesResponseType<WagePaymentDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Pay(WagePaymentRequest request, CancellationToken ct) =>
        this.ToActionResult(await wages.PayAsync(request, ct), p => StatusCode(StatusCodes.Status201Created, p));

    [HttpGet("employees/{id:guid}/statement")]
    [ProducesResponseType<WageStatementDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Statement(Guid id, CancellationToken ct) =>
        this.ToActionResult(await wages.StatementAsync(id, ct));
}
