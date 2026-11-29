using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TaskFlow.Api.Infrastructure;
using TaskFlow.Application.Ai;

namespace TaskFlow.Api.Controllers;

[ApiController]
[Authorize]
[EnableRateLimiting("ai")]
[Route("api")]
[Produces("application/json")]
public sealed class AiController(IAiService ai) : ControllerBase
{
    /// <summary>Suggests a priority, a short summary and subtasks for a draft task without saving anything.</summary>
    [HttpPost("ai/analyze")]
    [ProducesResponseType<TaskSuggestionDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Analyze(AnalyzeTaskRequest request, CancellationToken ct) =>
        this.ToActionResult(await ai.AnalyzeAsync(request, ct));

    /// <summary>Generates subtasks and a summary for an existing task and saves them.</summary>
    [HttpPost("tasks/{id:guid}/ai/breakdown")]
    [ProducesResponseType<BreakdownResultDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Breakdown(Guid id, CancellationToken ct) =>
        this.ToActionResult(await ai.BreakdownTaskAsync(id, ct));
}
