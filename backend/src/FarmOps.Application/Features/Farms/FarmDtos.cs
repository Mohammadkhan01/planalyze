using System.ComponentModel.DataAnnotations;
using FarmOps.Domain.Enums;

namespace FarmOps.Application.Features.Farms;

public sealed record FarmRequest(
    [Required, StringLength(120, MinimumLength = 1)] string Name,
    [StringLength(200)] string? Location);

public sealed record FarmDto(Guid Id, string Name, string? Location);

public sealed record UnitRequest(
    [Required] Guid FarmId,
    [Required, StringLength(100, MinimumLength = 1)] string Name,
    [EnumDataType(typeof(UnitType))] UnitType Type,
    [Range(0.001, 1_000_000)] decimal? Area);

public sealed record UnitUpdateRequest(
    [Required, StringLength(100, MinimumLength = 1)] string Name,
    [EnumDataType(typeof(UnitType))] UnitType Type,
    [Range(0.001, 1_000_000)] decimal? Area);

public sealed record UnitDto(Guid Id, Guid FarmId, string Name, UnitType Type, decimal? Area, bool IsArchived);
