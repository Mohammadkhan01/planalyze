using FarmOps.Domain.Allocation;
using FarmOps.Domain.Common;
using FarmOps.Domain.Entities;

namespace FarmOps.Application.Common;

/// <summary>Maps persistence entities to the plain inputs of the domain allocation engine.</summary>
public static class Slices
{
    public static CycleSlice From(ProductionCycle c) =>
        new(c.Id, c.FarmId, c.UnitId, c.Enterprise, c.StartDate, c.EndDate, c.HeadCount, null);

    public static ExpenseToAllocate ToAllocatable(Expense e) =>
        new(e.Id, e.FarmId, e.Scope, e.Enterprise, e.UnitId, e.CycleId, e.CoverageStart, e.CoverageEnd,
            Money.ToMinor(e.Amount), e.Method);
}
