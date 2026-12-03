using Microsoft.EntityFrameworkCore;
using FarmOps.Application.Abstractions;
using FarmOps.Application.Common;
using FarmOps.Domain.Allocation;
using FarmOps.Domain.Entities;
using FarmOps.Domain.Enums;

namespace FarmOps.Application.Features.Reports;

internal sealed record Ledger(
    IReadOnlyList<AllocationLine> Lines,
    Dictionary<Guid, Expense> Expenses,
    Dictionary<Guid, ProductionCycle> Cycles);

/// <summary>Spreads a farm's operating expenses over its cycles for a window, the one way every report does it.</summary>
internal static class CostLedger
{
    private static readonly AllocationEngine Engine = new();

    public static async Task<Ledger> BuildAsync(IAppDbContext db, Guid farmId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var cycles = await db.Cycles.AsNoTracking().Where(c => c.FarmId == farmId).ToListAsync(ct);
        var areas = await db.Units.AsNoTracking().Where(u => u.FarmId == farmId).ToDictionaryAsync(u => u.Id, u => u.Area, ct);
        var slices = cycles.Select(c => Slices.From(c) with { Area = areas.GetValueOrDefault(c.UnitId) }).ToList();

        var expenses = await db.Expenses.AsNoTracking()
            .Where(e => e.FarmId == farmId && e.Nature == ExpenseNature.Operating && e.CoverageEnd >= from && e.CoverageStart <= to)
            .ToListAsync(ct);

        var lines = Engine.Allocate(expenses.Select(Slices.ToAllocatable), slices, from, to);
        return new Ledger(lines, expenses.ToDictionary(e => e.Id), cycles.ToDictionary(c => c.Id));
    }
}
