using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using FarmOps.Application.Abstractions;
using FarmOps.Application.Common;
using FarmOps.Domain.Entities;

namespace FarmOps.Application.Features.Sales;

public sealed record CreateSaleRequest(
    Guid? Id,
    [Required] Guid CycleId,
    DateOnly SaleDate,
    [Required, StringLength(80, MinimumLength = 1)] string Product,
    [Range(0.001, 100_000_000)] decimal Quantity,
    [Required, StringLength(20, MinimumLength = 1)] string QuantityUnit,
    [Range(0, 1_000_000_000)] decimal Rate,
    [StringLength(120)] string? Buyer,
    [Range(0, 1_000_000_000)] decimal PaidAmount);

public sealed record SaleDto(
    Guid Id, Guid CycleId, string CycleName, DateOnly SaleDate, string Product, decimal Quantity, string QuantityUnit,
    decimal Rate, decimal Amount, string? Buyer, decimal PaidAmount, decimal Due);

public interface ISaleService
{
    Task<IReadOnlyList<SaleDto>> ListAsync(Guid? cycleId, DateOnly? from, DateOnly? to, CancellationToken ct);
    Task<Result<SaleDto>> CreateAsync(CreateSaleRequest request, CancellationToken ct);
}

public sealed class SaleService(IAppDbContext db, ICurrentUser currentUser, IClock clock) : ISaleService
{
    public async Task<IReadOnlyList<SaleDto>> ListAsync(Guid? cycleId, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        var q = db.Sales.AsNoTracking().AsQueryable();
        if (cycleId is { } c) q = q.Where(s => s.CycleId == c);
        if (from is { } f) q = q.Where(s => s.SaleDate >= f);
        if (to is { } t) q = q.Where(s => s.SaleDate <= t);

        var sales = await q.OrderByDescending(s => s.SaleDate).ThenByDescending(s => s.CreatedAtUtc).Take(500).ToListAsync(ct);
        var ids = sales.Select(s => s.CycleId).Distinct().ToList();
        var names = await db.Cycles.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        return sales.Select(s => ToDto(s, names.GetValueOrDefault(s.CycleId) ?? "")).ToList();
    }

    public async Task<Result<SaleDto>> CreateAsync(CreateSaleRequest r, CancellationToken ct)
    {
        if (r.Id is { } id)
        {
            var existing = await db.Sales.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct);
            if (existing is not null) return Result<SaleDto>.Success(await ToDtoAsync(existing, ct));
            if (await db.ExistsInAnyTenantAsync<Sale>(id, ct)) return Errors.Conflict("This id is already in use.");
        }

        var cycle = await db.Cycles.AsNoTracking().FirstOrDefaultAsync(c => c.Id == r.CycleId, ct);
        if (cycle is null) return Errors.NotFound("Cycle not found.");
        if (r.SaleDate < cycle.StartDate) return Errors.Rule("A sale cannot be dated before the cycle started.");
        if (r.SaleDate > clock.Today.AddDays(1)) return Errors.Validation("Sale date cannot be in the future.");

        var sale = new Sale(currentUser.TenantId, r.Id, r.CycleId, r.SaleDate, r.Product, r.Quantity, r.QuantityUnit, r.Rate, r.Buyer, r.PaidAmount);
        db.Sales.Add(sale);
        await db.SaveChangesAsync(ct);
        return Result<SaleDto>.Success(ToDto(sale, cycle.Name));
    }

    private async Task<SaleDto> ToDtoAsync(Sale s, CancellationToken ct) =>
        ToDto(s, await db.Cycles.Where(c => c.Id == s.CycleId).Select(c => c.Name).FirstOrDefaultAsync(ct) ?? "");

    private static SaleDto ToDto(Sale s, string cycleName) => new(
        s.Id, s.CycleId, cycleName, s.SaleDate, s.Product, s.Quantity, s.QuantityUnit, s.Rate, s.Amount, s.Buyer, s.PaidAmount, s.Due);
}
