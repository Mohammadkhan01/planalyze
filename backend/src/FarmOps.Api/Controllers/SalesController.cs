using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using FarmOps.Api.Infrastructure;
using FarmOps.Application.Features.Sales;

namespace FarmOps.Api.Controllers;

[ApiController]
[Authorize(Policy = Policies.CanViewFinance)]
[Route("api/v1/sales")]
[Produces("application/json")]
public sealed class SalesController(ISaleService sales) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<SaleDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] Guid? cycleId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct) =>
        Ok(await sales.ListAsync(cycleId, from, to, ct));

    [HttpPost]
    [ProducesResponseType<SaleDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(CreateSaleRequest request, CancellationToken ct) =>
        this.ToActionResult(await sales.CreateAsync(request, ct), s => StatusCode(StatusCodes.Status201Created, s));
}
