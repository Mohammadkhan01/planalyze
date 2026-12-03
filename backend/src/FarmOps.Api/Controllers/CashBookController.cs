using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using FarmOps.Api.Infrastructure;
using FarmOps.Application.Features.Accounts;

namespace FarmOps.Api.Controllers;

[ApiController]
[Authorize(Policy = Policies.CanViewFinance)]
[Route("api/v1/cashbook")]
[Produces("application/json")]
public sealed class CashBookController(ICashBookService book) : ControllerBase
{
    /// <summary>Every line of money in and out for the period, with a running balance. Leave the account empty for all accounts.</summary>
    [HttpGet]
    [ProducesResponseType<CashBookDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Book([FromQuery] Guid farmId, [FromQuery] Guid? accountId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct) =>
        this.ToActionResult(await book.BookAsync(farmId, accountId, from, to, ct));

    [HttpGet("accounts")]
    [ProducesResponseType<IReadOnlyList<AccountDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Accounts([FromQuery] Guid farmId, CancellationToken ct) =>
        this.ToActionResult(await book.AccountsAsync(farmId, ct));

    [HttpPost("accounts")]
    [ProducesResponseType<AccountDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateAccount(CreateAccountRequest request, CancellationToken ct) =>
        this.ToActionResult(await book.CreateAccountAsync(request, ct), a => StatusCode(StatusCodes.Status201Created, a));

    [HttpPut("accounts/{id:guid}")]
    [ProducesResponseType<AccountDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateAccount(Guid id, UpdateAccountRequest request, CancellationToken ct) =>
        this.ToActionResult(await book.UpdateAccountAsync(id, request, ct));

    [HttpDelete("accounts/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> RetireAccount(Guid id, CancellationToken ct) =>
        this.ToActionResult(await book.RetireAccountAsync(id, ct));

    /// <summary>Puts money in or takes it out by hand, or moves it between two accounts.</summary>
    [HttpPost("entries")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> AddEntry(AccountEntryRequest request, CancellationToken ct) =>
        this.ToActionResult(await book.AddEntryAsync(request, ct));

    [HttpDelete("entries/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteEntry(Guid id, CancellationToken ct) =>
        this.ToActionResult(await book.DeleteEntryAsync(id, ct));
}
