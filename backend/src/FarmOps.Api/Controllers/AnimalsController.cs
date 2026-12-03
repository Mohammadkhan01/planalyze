using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using FarmOps.Api.Infrastructure;
using FarmOps.Application.Features.Animals;
using FarmOps.Domain.Enums;

namespace FarmOps.Api.Controllers;

[ApiController]
[Route("api/v1/animals")]
[Produces("application/json")]
public sealed class AnimalsController(IAnimalService animals) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<AnimalListItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] Guid farmId, [FromQuery] AnimalStatus? status, CancellationToken ct) =>
        this.ToActionResult(await animals.ListAsync(farmId, status, ct));

    [HttpGet("{id:guid}")]
    [ProducesResponseType<AnimalDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct) =>
        this.ToActionResult(await animals.GetAsync(id, ct));

    /// <summary>Adds an animal. Any role can; only the owner or a manager can enter prices.</summary>
    [HttpPost]
    [ProducesResponseType<AnimalListItemDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(AnimalRequest request, CancellationToken ct) =>
        this.ToActionResult(await animals.CreateAsync(request, ct), a => StatusCode(StatusCodes.Status201Created, a));

    [HttpPut("{id:guid}")]
    [Authorize(Policy = Policies.CanManageStructure)]
    [ProducesResponseType<AnimalListItemDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, AnimalRequest request, CancellationToken ct) =>
        this.ToActionResult(await animals.UpdateAsync(id, request, ct));

    [HttpPost("{id:guid}/weights")]
    [ProducesResponseType<AnimalWeightDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> AddWeight(Guid id, WeightRequest request, CancellationToken ct) =>
        this.ToActionResult(await animals.AddWeightAsync(id, request, ct), w => StatusCode(StatusCodes.Status201Created, w));

    [HttpDelete("weights/{id:guid}")]
    [Authorize(Policy = Policies.CanManageStructure)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteWeight(Guid id, CancellationToken ct) =>
        this.ToActionResult(await animals.DeleteWeightAsync(id, ct));

    /// <summary>One milking for one animal. A second entry for the same animal, day and milking replaces the first.</summary>
    [HttpPost("{id:guid}/milk")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> AddMilk(Guid id, MilkRequest request, CancellationToken ct) =>
        this.ToActionResult(await animals.AddMilkAsync(id, request, ct));

    /// <summary>Milk for many animals in one go. Returns how many were saved.</summary>
    [HttpPost("milk-batch")]
    [ProducesResponseType<int>(StatusCodes.Status200OK)]
    public async Task<IActionResult> AddMilkBatch(MilkBatchRequest request, CancellationToken ct) =>
        this.ToActionResult(await animals.AddMilkBatchAsync(request, ct));

    /// <summary>The cows to milk, with what each gave on the day and its average over the last week.</summary>
    [HttpGet("milk-sheet")]
    [ProducesResponseType<IReadOnlyList<MilkSheetRowDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> MilkSheet([FromQuery] Guid farmId, [FromQuery] DateOnly? date, CancellationToken ct) =>
        this.ToActionResult(await animals.MilkSheetAsync(farmId, date, ct));

    /// <summary>Records a breeding, a calving (optionally creating the calves) or a note.</summary>
    [HttpPost("{id:guid}/events")]
    [ProducesResponseType<AnimalEventDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> AddEvent(Guid id, AnimalEventRequest request, CancellationToken ct) =>
        this.ToActionResult(await animals.AddEventAsync(id, request, ct), e => StatusCode(StatusCodes.Status201Created, e));

    /// <summary>Marks an animal sold or dead. When it belongs to a batch the head count (and a priced sale) is recorded too.</summary>
    [HttpPost("{id:guid}/exit")]
    [ProducesResponseType<AnimalListItemDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Exit(Guid id, AnimalExitRequest request, CancellationToken ct) =>
        this.ToActionResult(await animals.ExitAsync(id, request, ct));

    /// <summary>
    /// What the fattening animals are expected to weigh and fetch on a sale date, and what is left after costs.
    /// An estimate from past weighings, assuming each animal keeps gaining at its own pace.
    /// </summary>
    [HttpGet("eid-plan")]
    [Authorize(Policy = Policies.CanViewFinance)]
    [ProducesResponseType<EidPlanDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> EidPlan(
        [FromQuery] Guid farmId, [FromQuery] DateOnly targetDate, [FromQuery] decimal? pricePerKg, [FromQuery] decimal? dailyGainKg, [FromQuery] decimal? wantedKg,
        CancellationToken ct) =>
        this.ToActionResult(await animals.EidPlanAsync(farmId, targetDate, pricePerKg, dailyGainKg, wantedKg, ct));
}
