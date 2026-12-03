using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using FarmOps.Api.Infrastructure;
using FarmOps.Application.Features.Accounts;

namespace FarmOps.Api.Controllers;

[ApiController]
[Authorize(Policy = Policies.CanViewFinance)]
[Route("api/v1/suppliers")]
[Produces("application/json")]
public sealed class SuppliersController(ISupplierService suppliers) : ControllerBase
{
    /// <summary>What is owed to each supplier, from purchases on credit and amounts owed before the app was used.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<SupplierBalanceDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Balances([FromQuery] Guid farmId, CancellationToken ct) =>
        this.ToActionResult(await suppliers.BalancesAsync(farmId, ct));

    [HttpGet("statement")]
    [ProducesResponseType<SupplierStatementDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Statement([FromQuery] Guid farmId, [FromQuery] string supplier, CancellationToken ct) =>
        this.ToActionResult(await suppliers.StatementAsync(farmId, supplier, ct));

    [HttpPost("payments")]
    [ProducesResponseType<SupplierEntryDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Pay(SupplierPaymentRequest request, CancellationToken ct) =>
        this.ToActionResult(await suppliers.PayAsync(request, ct), e => StatusCode(StatusCodes.Status201Created, e));

    /// <summary>Records what was already owed to a supplier before the app was used.</summary>
    [HttpPost("opening")]
    [ProducesResponseType<SupplierEntryDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Opening(SupplierOpeningRequest request, CancellationToken ct) =>
        this.ToActionResult(await suppliers.AddOpeningAsync(request, ct), e => StatusCode(StatusCodes.Status201Created, e));
}
