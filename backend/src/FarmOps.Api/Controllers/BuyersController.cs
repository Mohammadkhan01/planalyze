using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using FarmOps.Api.Infrastructure;
using FarmOps.Application.Features.Buyers;

namespace FarmOps.Api.Controllers;

[ApiController]
[Route("api/v1/buyers")]
[Produces("application/json")]
public sealed class BuyersController(IBuyerService buyers) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = Policies.CanViewFinance)]
    [ProducesResponseType<IReadOnlyList<BuyerBalanceDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Balances([FromQuery] Guid farmId, CancellationToken ct) =>
        this.ToActionResult(await buyers.BalancesAsync(farmId, ct));

    [HttpGet("statement")]
    [Authorize(Policy = Policies.CanViewFinance)]
    [ProducesResponseType<BuyerStatementDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Statement([FromQuery] Guid farmId, [FromQuery] string buyer, CancellationToken ct) =>
        this.ToActionResult(await buyers.StatementAsync(farmId, buyer, ct));

    /// <summary>Groups of names that probably belong to one buyer, such as "Rahim" and "Rahim Bepary".</summary>
    [HttpGet("duplicates")]
    [Authorize(Policy = Policies.CanViewFinance)]
    [ProducesResponseType<IReadOnlyList<DuplicateBuyersDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Duplicates([FromQuery] Guid farmId, CancellationToken ct) =>
        this.ToActionResult(await buyers.DuplicatesAsync(farmId, ct));

    /// <summary>Moves every sale and payment of one name onto another. Returns how many rows changed.</summary>
    [HttpPost("merge")]
    [Authorize(Policy = Policies.CanViewFinance)]
    [ProducesResponseType<int>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Merge(MergeBuyersRequest request, CancellationToken ct) =>
        this.ToActionResult(await buyers.MergeAsync(request, ct));

    [HttpPost("payments")]
    [ProducesResponseType<BuyerPaymentDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> RecordPayment(BuyerPaymentRequest request, CancellationToken ct) =>
        this.ToActionResult(await buyers.RecordPaymentAsync(request, ct), p => StatusCode(StatusCodes.Status201Created, p));
}
