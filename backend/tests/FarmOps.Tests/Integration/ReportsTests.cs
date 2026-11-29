using System.Net;
using System.Net.Http.Json;
using FarmOps.Application.Features.Reports;
using FarmOps.Application.Features.Sales;
using FarmOps.Domain.Enums;

namespace FarmOps.Tests.Integration;

/// <summary>
/// Checks P&amp;L against a hand-calculated month (June 2026, 30 days):
/// electricity 3000 over the month, fish running all month and broilers from 16 June.
/// Days 1-15: fish carries 100/day = 1500. Days 16-30: 50/50 = 750 each. Fish 2250, broilers 750.
/// </summary>
public sealed class ReportsTests(ApiFactory factory) : ApiTestBase(factory)
{
    private static readonly DateOnly June1 = new(2026, 6, 1);
    private static readonly DateOnly June30 = new(2026, 6, 30);

    private async Task<(HttpClient Client, Guid FarmId, Guid FishId, Guid BroilerId)> ArrangeAsync()
    {
        var client = await OwnerAsync();
        var farm = await CreateFarmAsync(client);
        var pond = await CreateUnitAsync(client, farm.Id, "Pond 1");
        var shed = await CreateUnitAsync(client, farm.Id, "Shed 1", UnitType.Shed);
        var fish = await StartCycleAsync(client, pond.Id, EnterpriseType.Fish, "Fish", June1, 1000);
        var broilers = await StartCycleAsync(client, shed.Id, EnterpriseType.Poultry, "Broilers", June1.AddDays(15), 3000);

        await AddExpenseAsync(client, Expense(farm.Id, 3000, June30, "Electricity", from: June1, to: June30));
        await AddExpenseAsync(client, Expense(farm.Id, 1000, June1.AddDays(16), "Feed", ExpenseScope.Cycle, cycleId: broilers.Id));
        await client.PostAsJsonAsync("/api/v1/sales",
            new CreateSaleRequest(null, fish.Id, June1.AddDays(19), "Rui", 500, "kg", 10, "Trader", 2000), Json);
        return (client, farm.Id, fish.Id, broilers.Id);
    }

    [Fact]
    public async Task Cycle_pnl_matches_the_hand_calculated_figures()
    {
        var (client, _, fishId, broilerId) = await ArrangeAsync();

        var fish = await ReadAsync<CyclePnlDto>(await client.GetAsync($"/api/v1/cycles/{fishId}/pnl"));
        Assert.Equal(5000m, fish.Revenue);
        Assert.Equal(0m, fish.DirectCost);
        Assert.Equal(2250m, fish.AllocatedCost);
        Assert.Equal(2250m, fish.TotalCost);
        Assert.Equal(2750m, fish.Profit);
        Assert.Equal(55.0m, fish.MarginPercent);
        Assert.Equal(2.25m, fish.CostPerHead);

        var broilers = await ReadAsync<CyclePnlDto>(await client.GetAsync($"/api/v1/cycles/{broilerId}/pnl?from=2026-06-01&to=2026-06-30"));
        Assert.Equal(1000m, broilers.DirectCost);
        Assert.Equal(750m, broilers.AllocatedCost);
        Assert.Equal(-1750m, broilers.Profit);
        Assert.Null(broilers.MarginPercent);
        Assert.Equal(["Feed", "Electricity"], broilers.Breakdown.Select(b => b.Category));
    }

    [Fact]
    public async Task Farm_pnl_totals_equal_the_sum_of_cycles_plus_idle_overhead()
    {
        var (client, farmId, _, _) = await ArrangeAsync();

        // 300 of goat-only cost on 1-3 June: no goat cycle exists, so it is idle overhead.
        await AddExpenseAsync(client, Expense(farmId, 300, June1, "Medicine", ExpenseScope.Enterprise,
            enterprise: EnterpriseType.Goat, from: June1, to: June1.AddDays(2)));
        await AddExpenseAsync(client, Expense(farmId, 22000, June1, "Equipment", nature: ExpenseNature.Capital));

        var pnl = await ReadAsync<FarmPnlDto>(await client.GetAsync($"/api/v1/reports/farm-pnl?farmId={farmId}&from=2026-06-01&to=2026-06-30"));

        Assert.Equal(5000m, pnl.Revenue);
        Assert.Equal(4000m, pnl.CycleCost);
        Assert.Equal(300m, pnl.IdleOverhead);
        Assert.Equal(700m, pnl.Profit);
        Assert.Equal(22000m, pnl.ExcludedSpending);
        Assert.Equal(pnl.CycleCost, pnl.Cycles.Sum(c => c.Cost));
        Assert.Equal(pnl.Revenue - pnl.CycleCost - pnl.IdleOverhead, pnl.Profit);
        Assert.Equal(4300m, pnl.CostByCategory.Sum(c => c.Amount));
    }

    [Fact]
    public async Task Reports_respect_the_requested_window()
    {
        var (client, farmId, _, _) = await ArrangeAsync();

        var firstHalf = await ReadAsync<FarmPnlDto>(await client.GetAsync($"/api/v1/reports/farm-pnl?farmId={farmId}&from=2026-06-01&to=2026-06-15"));
        Assert.Equal(1500m, firstHalf.CycleCost);
        Assert.Equal(0m, firstHalf.Revenue);

        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.GetAsync($"/api/v1/reports/farm-pnl?farmId={farmId}&from=2026-06-10&to=2026-06-01")).StatusCode);
    }

    [Fact]
    public async Task Sales_validate_dates_and_payment()
    {
        var (client, _, fishId, _) = await ArrangeAsync();

        var early = await client.PostAsJsonAsync("/api/v1/sales",
            new CreateSaleRequest(null, fishId, June1.AddDays(-1), "Rui", 1, "kg", 10, null, 0), Json);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, early.StatusCode);

        var overpaid = await client.PostAsJsonAsync("/api/v1/sales",
            new CreateSaleRequest(null, fishId, June1.AddDays(2), "Rui", 1, "kg", 10, null, 11), Json);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, overpaid.StatusCode);

        var sales = await ReadAsync<List<SaleDto>>(await client.GetAsync($"/api/v1/sales?cycleId={fishId}"));
        var sale = Assert.Single(sales);
        Assert.Equal(3000m, sale.Due);
    }
}
