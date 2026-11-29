using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using FarmOps.Api.Infrastructure;
using FarmOps.Application.Features.Stock;

namespace FarmOps.Api.Controllers;

[ApiController]
[Route("api/v1/stock")]
[Produces("application/json")]
public sealed class StockController(IStockService stock) : ControllerBase
{
    /// <summary>Feed, medicine and other supplies with their current balance and a low-stock flag.</summary>
    [HttpGet("items")]
    [ProducesResponseType<IReadOnlyList<StockItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Items([FromQuery] Guid farmId, CancellationToken ct) =>
        this.ToActionResult(await stock.ListAsync(farmId, ct));

    [HttpPost("items")]
    [Authorize(Policy = Policies.CanManageStructure)]
    [ProducesResponseType<StockItemDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateItem(StockItemRequest request, CancellationToken ct) =>
        this.ToActionResult(await stock.CreateItemAsync(request, ct), i => StatusCode(StatusCodes.Status201Created, i));

    [HttpPut("items/{id:guid}")]
    [Authorize(Policy = Policies.CanManageStructure)]
    public async Task<IActionResult> UpdateItem(Guid id, StockItemUpdateRequest request, CancellationToken ct) =>
        this.ToActionResult(await stock.UpdateItemAsync(id, request, ct));

    [HttpDelete("items/{id:guid}")]
    [Authorize(Policy = Policies.CanManageStructure)]
    public async Task<IActionResult> RetireItem(Guid id, CancellationToken ct) =>
        this.ToActionResult(await stock.RetireItemAsync(id, ct));

    /// <summary>Stock in (with an optional cost that is booked as an expense), stock used, or a correction. Workers can only record use.</summary>
    [HttpPost("movements")]
    [ProducesResponseType<StockMovementDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Record(CreateStockMovementRequest request, CancellationToken ct) =>
        this.ToActionResult(await stock.RecordAsync(request, ct), m => StatusCode(StatusCodes.Status201Created, m));

    [HttpGet("movements")]
    [ProducesResponseType<IReadOnlyList<StockMovementDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> History([FromQuery] Guid farmId, [FromQuery] Guid? itemId, [FromQuery] int days = 30, CancellationToken ct = default) =>
        this.ToActionResult(await stock.HistoryAsync(farmId, itemId, days, ct));
}
