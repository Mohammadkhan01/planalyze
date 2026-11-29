using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using FarmOps.Api.Infrastructure;
using FarmOps.Application.Features.Ai;

namespace FarmOps.Api.Controllers;

[ApiController]
[Authorize(Policy = Policies.CanViewFinance)]
[EnableRateLimiting("ai")]
[Route("api/v1/ai")]
[Produces("application/json")]
public sealed class AiController(IAiService ai) : ControllerBase
{
    /// <summary>
    /// Turns one sentence (Bangla, English or mixed) into an expense draft with per-field confidence and warnings.
    /// Nothing is saved: the client pre-fills the normal expense form and the user confirms.
    /// </summary>
    [HttpPost("expense-draft")]
    [ProducesResponseType<ExpenseDraftDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ExpenseDraft(ExpenseDraftRequest request, CancellationToken ct) =>
        this.ToActionResult(await ai.DraftExpenseAsync(request, ct));
}
