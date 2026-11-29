using System.ComponentModel.DataAnnotations;
using FarmOps.Domain.Enums;

namespace FarmOps.Application.Features.Cycles;

public sealed record StartCycleRequest(
    [Required] Guid UnitId,
    [EnumDataType(typeof(EnterpriseType))] EnterpriseType Enterprise,
    [Required, StringLength(120, MinimumLength = 1)] string Name,
    DateOnly StartDate,
    [Range(0.001, 100_000_000)] decimal? HeadCount,
    DateOnly? ExpectedEndDate = null,
    [Range(0, 1_000_000_000)] decimal? ExpectedRevenue = null);

public sealed record ForecastRequest(
    DateOnly? ExpectedEndDate,
    [Range(0, 1_000_000_000)] decimal? ExpectedRevenue);

public sealed record CloseCycleRequest(DateOnly EndDate);

public sealed record CycleDto(
    Guid Id, Guid FarmId, Guid UnitId, string UnitName, EnterpriseType Enterprise, string Name,
    CycleStatus Status, DateOnly StartDate, DateOnly? EndDate, decimal? HeadCount,
    DateOnly? ExpectedEndDate, decimal? ExpectedRevenue);
