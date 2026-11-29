using System.Net;
using System.Net.Http.Json;
using FarmOps.Application.Features.Cycles;
using FarmOps.Application.Features.Reports;
using FarmOps.Application.Features.Sales;
using FarmOps.Domain.Enums;

namespace FarmOps.Tests.Integration;

/// <summary>
/// A hand-calculated 10 June 2026. Electricity 1000 over 1-10 June: fish alone for four days (100/day), then fish and
/// broilers share (50 each). Fish cost to date 700, broilers 300. Fish run-rate over its 10 days is 70/day, so with
/// 10 days to go the projected cost is 1400 against an expected 10000.
/// </summary>
public sealed class OperationsTests(ApiFactory factory) : ApiTestBase(factory)
{
    private static readonly DateOnly June1 = new(2026, 6, 1);
    private static readonly DateOnly June10 = new(2026, 6, 10);

    private async Task<(HttpClient Client, Guid FarmId, CycleDto Fish, CycleDto Broilers)> ArrangeAsync()
    {
        var client = await OwnerAsync();
        var farm = await CreateFarmAsync(client);
        var pond = await CreateUnitAsync(client, farm.Id, "Pond 1");
        var shed = await CreateUnitAsync(client, farm.Id, "Shed 1", UnitType.Shed);

        var fish = await ReadAsync<CycleDto>(await client.PostAsJsonAsync("/api/v1/cycles",
            new StartCycleRequest(pond.Id, EnterpriseType.Fish, "Fish", June1, 1000, new DateOnly(2026, 6, 20), 10000), Json));
        var broilers = await StartCycleAsync(client, shed.Id, EnterpriseType.Poultry, "Broilers", June1.AddDays(4), 500);

        await AddExpenseAsync(client, Expense(farm.Id, 1000, June10, "Electricity", from: June1, to: June10));
        await client.PostAsJsonAsync("/api/v1/sales",
            new CreateSaleRequest(null, fish.Id, June1.AddDays(4), "Rui", 20, "kg", 100, null, 0), Json);
        return (client, farm.Id, fish, broilers);
    }

    [Fact]
    public async Task Daily_operations_match_the_hand_calculated_day()
    {
        var (client, farmId, fish, broilers) = await ArrangeAsync();

        var ops = await ReadAsync<DailyOperationsDto>(await client.GetAsync($"/api/v1/reports/daily-operations?farmId={farmId}&date=2026-06-10"));

        Assert.Equal(100m, ops.CostToday);
        Assert.Equal(0m, ops.IdleCostToday);
        Assert.Equal(1000m, ops.PaidToday);
        Assert.Equal(14, ops.Last14Days.Count);
        Assert.Equal(June10, ops.Last14Days[^1].Date);
        Assert.Equal(2000m, ops.Last14Days.Single(p => p.Date == new DateOnly(2026, 6, 5)).Revenue);
        Assert.Equal(1000m, ops.MonthCost);
        Assert.Equal(2000m, ops.MonthRevenue);
        Assert.Equal(1000m, ops.MonthProfit);

        var f = ops.Cycles.Single(c => c.CycleId == fish.Id);
        Assert.Equal(10, f.DaysRunning);
        Assert.Equal(50m, f.CostToday);
        Assert.Equal(70m, f.AvgDailyCost);
        Assert.Equal(700m, f.CostToDate);
        Assert.Equal(2000m, f.RevenueToDate);
        Assert.Equal(1300m, f.ProfitToDate);
        Assert.Equal(10, f.DaysRemaining);
        Assert.Equal(1400m, f.ProjectedCost);
        Assert.Equal(10000m, f.ProjectedRevenue);
        Assert.Equal(8600m, f.ProjectedProfit);
        Assert.Equal(86.0m, f.ProjectedMarginPercent);
        Assert.Equal(OutlookStatus.OnTrack, f.Status);

        var b = ops.Cycles.Single(c => c.CycleId == broilers.Id);
        Assert.Equal(300m, b.CostToDate);
        Assert.Equal(50m, b.AvgDailyCost);
        Assert.Equal(OutlookStatus.NoForecast, b.Status);
        Assert.Null(b.ProjectedProfit);

        Assert.Equal(8600m, ops.ProjectedProfit);
        Assert.Equal(1, ops.CyclesWithForecast);
    }

    [Fact]
    public async Task Stocking_costs_count_so_far_but_do_not_inflate_the_running_rate()
    {
        var (client, farmId, fish, _) = await ArrangeAsync();
        await AddExpenseAsync(client, Expense(farmId, 700, June1, "Seed", ExpenseScope.Cycle, cycleId: fish.Id));

        var ops = await ReadAsync<DailyOperationsDto>(await client.GetAsync($"/api/v1/reports/daily-operations?farmId={farmId}&date=2026-06-10"));
        var f = ops.Cycles.Single(c => c.CycleId == fish.Id);

        Assert.Equal(1400m, f.CostToDate);
        Assert.Equal(70m, f.AvgDailyCost);
        Assert.Equal(2100m, f.ProjectedCost);
        Assert.Equal(7900m, f.ProjectedProfit);
    }

    [Fact]
    public async Task Only_cycles_running_on_the_day_are_listed_and_the_future_is_rejected()
    {
        var (client, farmId, _, _) = await ArrangeAsync();

        var before = await ReadAsync<DailyOperationsDto>(await client.GetAsync($"/api/v1/reports/daily-operations?farmId={farmId}&date=2026-06-02"));
        Assert.Equal("Fish", Assert.Single(before.Cycles).Name);

        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.GetAsync($"/api/v1/reports/daily-operations?farmId={farmId}&date=2999-01-01")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/v1/reports/daily-operations?farmId={Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task Forecast_can_be_changed_and_is_validated()
    {
        var (client, farmId, _, broilers) = await ArrangeAsync();

        var ok = await client.PutAsJsonAsync($"/api/v1/cycles/{broilers.Id}/forecast", new ForecastRequest(new DateOnly(2026, 6, 30), 8000), Json);
        var updated = await ReadAsync<CycleDto>(ok);
        Assert.Equal(8000m, updated.ExpectedRevenue);

        var ops = await ReadAsync<DailyOperationsDto>(await client.GetAsync($"/api/v1/reports/daily-operations?farmId={farmId}&date=2026-06-10"));
        Assert.Equal(2, ops.CyclesWithForecast);

        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await client.PutAsJsonAsync($"/api/v1/cycles/{broilers.Id}/forecast", new ForecastRequest(June1, 100), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PutAsJsonAsync($"/api/v1/cycles/{broilers.Id}/forecast", new ForecastRequest(null, -5), Json)).StatusCode);
    }

    [Fact]
    public async Task Workers_cannot_see_operations_or_change_forecasts_and_other_tenants_get_404()
    {
        var (client, farmId, fish, _) = await ArrangeAsync();
        var worker = await MemberAsync(client, UserRole.Worker);
        var stranger = await OwnerAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await worker.GetAsync($"/api/v1/reports/daily-operations?farmId={farmId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await worker.PutAsJsonAsync($"/api/v1/cycles/{fish.Id}/forecast", new ForecastRequest(null, 1), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/v1/reports/daily-operations?farmId={farmId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await stranger.PutAsJsonAsync($"/api/v1/cycles/{fish.Id}/forecast", new ForecastRequest(null, 1), Json)).StatusCode);
    }
}
