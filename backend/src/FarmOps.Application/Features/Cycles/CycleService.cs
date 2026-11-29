using Microsoft.EntityFrameworkCore;
using FarmOps.Application.Abstractions;
using FarmOps.Application.Common;
using FarmOps.Domain.Entities;
using FarmOps.Domain.Enums;

namespace FarmOps.Application.Features.Cycles;

public interface ICycleService
{
    Task<IReadOnlyList<CycleDto>> ListAsync(Guid? farmId, CycleStatus? status, CancellationToken ct);
    Task<Result<CycleDto>> GetAsync(Guid id, CancellationToken ct);
    Task<Result<CycleDto>> StartAsync(StartCycleRequest request, CancellationToken ct);
    Task<Result<CycleDto>> CloseAsync(Guid id, CloseCycleRequest request, CancellationToken ct);
    Task<Result<CycleDto>> SetForecastAsync(Guid id, ForecastRequest request, CancellationToken ct);
}

public sealed class CycleService(IAppDbContext db, ICurrentUser currentUser) : ICycleService
{
    public async Task<IReadOnlyList<CycleDto>> ListAsync(Guid? farmId, CycleStatus? status, CancellationToken ct)
    {
        var query = db.Cycles.AsNoTracking().AsQueryable();
        if (farmId is { } f) query = query.Where(c => c.FarmId == f);
        if (status is { } s) query = query.Where(c => c.Status == s);

        return await Project(query.OrderBy(c => c.Status).ThenByDescending(c => c.StartDate)).ToListAsync(ct);
    }

    public async Task<Result<CycleDto>> GetAsync(Guid id, CancellationToken ct)
    {
        var dto = await Project(db.Cycles.AsNoTracking().Where(c => c.Id == id)).FirstOrDefaultAsync(ct);
        return dto is null ? Errors.NotFound("Cycle not found.") : Result<CycleDto>.Success(dto);
    }

    public async Task<Result<CycleDto>> StartAsync(StartCycleRequest request, CancellationToken ct)
    {
        var unit = await db.Units.FirstOrDefaultAsync(u => u.Id == request.UnitId, ct);
        if (unit is null) return Errors.NotFound("Unit not found.");
        if (unit.ArchivedAtUtc is not null) return Errors.Rule("This unit is archived.");

        var alreadyActive = await db.Cycles.AnyAsync(
            c => c.UnitId == unit.Id && c.Enterprise == request.Enterprise && c.Status == CycleStatus.Active, ct);
        if (alreadyActive)
            return Errors.Conflict($"This unit already has an active {request.Enterprise} cycle. Close it before starting another.");

        var cycle = new ProductionCycle(
            currentUser.TenantId, unit.FarmId, unit.Id, request.Enterprise, request.Name, request.StartDate, request.HeadCount);
        cycle.SetForecast(request.ExpectedEndDate, request.ExpectedRevenue);
        db.Cycles.Add(cycle);
        await db.SaveChangesAsync(ct);

        return await GetAsync(cycle.Id, ct);
    }

    public async Task<Result<CycleDto>> CloseAsync(Guid id, CloseCycleRequest request, CancellationToken ct)
    {
        var cycle = await db.Cycles.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (cycle is null) return Errors.NotFound("Cycle not found.");

        cycle.Close(request.EndDate);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<Result<CycleDto>> SetForecastAsync(Guid id, ForecastRequest request, CancellationToken ct)
    {
        var cycle = await db.Cycles.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (cycle is null) return Errors.NotFound("Cycle not found.");

        cycle.SetForecast(request.ExpectedEndDate, request.ExpectedRevenue);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    private IQueryable<CycleDto> Project(IQueryable<ProductionCycle> query) =>
        query.Join(db.Units, c => c.UnitId, u => u.Id, (c, u) => new CycleDto(
            c.Id, c.FarmId, c.UnitId, u.Name, c.Enterprise, c.Name, c.Status, c.StartDate, c.EndDate, c.HeadCount, c.ExpectedEndDate, c.ExpectedRevenue));
}
