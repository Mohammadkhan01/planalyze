using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using FarmOps.Api.Infrastructure;
using FarmOps.Application.Common;
using FarmOps.Application.Features.Expenses;
using FarmOps.Domain.Enums;

namespace FarmOps.Api.Controllers;

[ApiController]
[Authorize(Policy = Policies.CanViewFinance)]
[Route("api/v1")]
[Produces("application/json")]
public sealed class ExpensesController(IExpenseService expenses) : ControllerBase
{
    [HttpGet("expense-categories")]
    [ProducesResponseType<IReadOnlyList<ExpenseCategoryDto>>(StatusCodes.Status200OK)]
    public IActionResult Categories() => Ok(expenses.Categories());

    [HttpGet("expenses")]
    [ProducesResponseType<PagedResult<ExpenseDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromQuery] Guid? farmId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery] string? category, [FromQuery] ExpenseNature? nature,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        this.ToActionResult(await expenses.ListAsync(new ExpenseQuery(farmId, from, to, category, nature, page, pageSize), ct));

    /// <summary>Records an expense once, with a scope; it is spread across cycles when reports are built.</summary>
    [HttpPost("expenses")]
    [ProducesResponseType<ExpenseDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ExpenseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create(CreateExpenseRequest request, CancellationToken ct) =>
        this.ToActionResult(await expenses.CreateAsync(request, ct), e => StatusCode(StatusCodes.Status201Created, e));

    /// <summary>Expenses are append-only. A correction is a new row holding a signed delta.</summary>
    [HttpPost("expenses/{id:guid}/adjust")]
    [ProducesResponseType<ExpenseDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Adjust(Guid id, AdjustExpenseRequest request, CancellationToken ct) =>
        this.ToActionResult(await expenses.AdjustAsync(id, request, ct), e => StatusCode(StatusCodes.Status201Created, e));

    /// <summary>Explains how one expense is split across cycles ("how was this split?").</summary>
    [HttpGet("expenses/{id:guid}/allocation")]
    [ProducesResponseType<ExpenseAllocationDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Allocation(Guid id, CancellationToken ct) =>
        this.ToActionResult(await expenses.GetAllocationAsync(id, ct));
}
