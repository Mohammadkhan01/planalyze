using Microsoft.AspNetCore.Mvc;
using FarmOps.Api.Infrastructure;
using FarmOps.Application.Features.Collections;

namespace FarmOps.Api.Controllers;

[ApiController]
[Route("api/v1/collections")]
[Produces("application/json")]
public sealed class CollectionsController(ICollectionService collections) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<CollectionDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(CreateCollectionRequest request, CancellationToken ct) =>
        this.ToActionResult(await collections.CreateAsync(request, ct), c => StatusCode(StatusCodes.Status201Created, c));

    [HttpGet]
    [ProducesResponseType<CollectionListDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] Guid farmId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct) =>
        this.ToActionResult(await collections.ListAsync(farmId, from, to, ct));

    [HttpGet("suggestions")]
    [ProducesResponseType<CollectionSuggestionsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Suggestions([FromQuery] Guid farmId, CancellationToken ct) =>
        this.ToActionResult(await collections.SuggestionsAsync(farmId, ct));
}
