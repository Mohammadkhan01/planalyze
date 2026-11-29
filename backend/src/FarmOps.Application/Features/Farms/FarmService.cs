using Microsoft.EntityFrameworkCore;
using FarmOps.Application.Abstractions;
using FarmOps.Application.Common;
using FarmOps.Domain.Entities;

namespace FarmOps.Application.Features.Farms;

public interface IFarmService
{
    Task<IReadOnlyList<FarmDto>> ListFarmsAsync(CancellationToken ct);
    Task<Result<FarmDto>> CreateFarmAsync(FarmRequest request, CancellationToken ct);
    Task<Result<FarmDto>> UpdateFarmAsync(Guid id, FarmRequest request, CancellationToken ct);

    Task<IReadOnlyList<UnitDto>> ListUnitsAsync(Guid? farmId, bool includeArchived, CancellationToken ct);
    Task<Result<UnitDto>> CreateUnitAsync(UnitRequest request, CancellationToken ct);
    Task<Result<UnitDto>> UpdateUnitAsync(Guid id, UnitUpdateRequest request, CancellationToken ct);
    Task<Result> ArchiveUnitAsync(Guid id, CancellationToken ct);
}

public sealed class FarmService(IAppDbContext db, ICurrentUser currentUser) : IFarmService
{
    public async Task<IReadOnlyList<FarmDto>> ListFarmsAsync(CancellationToken ct) =>
        await db.Farms.AsNoTracking().OrderBy(f => f.Name).Select(f => new FarmDto(f.Id, f.Name, f.Location)).ToListAsync(ct);

    public async Task<Result<FarmDto>> CreateFarmAsync(FarmRequest request, CancellationToken ct)
    {
        var farm = new Farm(currentUser.TenantId, request.Name, request.Location);
        db.Farms.Add(farm);
        await db.SaveChangesAsync(ct);
        return Result<FarmDto>.Success(new FarmDto(farm.Id, farm.Name, farm.Location));
    }

    public async Task<Result<FarmDto>> UpdateFarmAsync(Guid id, FarmRequest request, CancellationToken ct)
    {
        var farm = await db.Farms.FirstOrDefaultAsync(f => f.Id == id, ct);
        if (farm is null) return Errors.NotFound("Farm not found.");

        farm.Rename(request.Name, request.Location);
        await db.SaveChangesAsync(ct);
        return Result<FarmDto>.Success(new FarmDto(farm.Id, farm.Name, farm.Location));
    }

    public async Task<IReadOnlyList<UnitDto>> ListUnitsAsync(Guid? farmId, bool includeArchived, CancellationToken ct)
    {
        var query = db.Units.AsNoTracking().Where(u => includeArchived || u.ArchivedAtUtc == null);
        if (farmId is { } f) query = query.Where(u => u.FarmId == f);

        return await query.OrderBy(u => u.Name)
            .Select(u => new UnitDto(u.Id, u.FarmId, u.Name, u.Type, u.Area, u.ArchivedAtUtc != null))
            .ToListAsync(ct);
    }

    public async Task<Result<UnitDto>> CreateUnitAsync(UnitRequest request, CancellationToken ct)
    {
        if (!await db.Farms.AnyAsync(f => f.Id == request.FarmId, ct))
            return Errors.NotFound("Farm not found.");

        var unit = new ProductionUnit(currentUser.TenantId, request.FarmId, request.Name, request.Type, request.Area);
        db.Units.Add(unit);
        await db.SaveChangesAsync(ct);
        return Result<UnitDto>.Success(ToDto(unit));
    }

    public async Task<Result<UnitDto>> UpdateUnitAsync(Guid id, UnitUpdateRequest request, CancellationToken ct)
    {
        var unit = await db.Units.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (unit is null) return Errors.NotFound("Unit not found.");

        unit.Update(request.Name, request.Type, request.Area);
        await db.SaveChangesAsync(ct);
        return Result<UnitDto>.Success(ToDto(unit));
    }

    public async Task<Result> ArchiveUnitAsync(Guid id, CancellationToken ct)
    {
        var unit = await db.Units.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (unit is null) return Result.Failure(Errors.NotFound("Unit not found."));

        if (await db.Cycles.AnyAsync(c => c.UnitId == id && c.Status == FarmOps.Domain.Enums.CycleStatus.Active, ct))
            return Result.Failure(Errors.Rule("Close the unit's active cycles before archiving it."));

        unit.Archive();
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    private static UnitDto ToDto(ProductionUnit u) => new(u.Id, u.FarmId, u.Name, u.Type, u.Area, u.ArchivedAtUtc != null);
}
