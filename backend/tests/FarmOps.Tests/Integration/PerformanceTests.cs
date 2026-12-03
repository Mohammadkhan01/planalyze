using System.Net;
using System.Net.Http.Json;
using FarmOps.Application.Features.Collections;
using FarmOps.Application.Features.Reports;
using FarmOps.Application.Features.Sales;
using FarmOps.Application.Features.Stock;
using FarmOps.Domain.Enums;

namespace FarmOps.Tests.Integration;

public sealed class PerformanceTests(ApiFactory factory) : ApiTestBase(factory)
{
    private static DateOnly Today => TestClock.Today;

    private static async Task<List<BatchPerformanceDto>> BatchesAsync(HttpClient c, Guid farmId) =>
        await ReadAsync<List<BatchPerformanceDto>>(await c.GetAsync($"/api/v1/reports/batch-performance?farmId={farmId}"));

    private static async Task<StockItemDto> FeedAsync(HttpClient c, Guid farmId, string unit = "kg")
    {
        var response = await c.PostAsJsonAsync("/api/v1/stock/items", new StockItemRequest(null, farmId, "Broiler feed", StockCategory.Feed, unit, 0), Json);
        response.EnsureSuccessStatusCode();
        return await ReadAsync<StockItemDto>(response);
    }

    [Fact]
    public async Task A_broiler_batch_shows_feed_conversion_death_rate_and_cost_per_kg()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var shed = await CreateUnitAsync(owner, farm.Id, "Shed 1", UnitType.Shed);
        var batch = await StartCycleAsync(owner, shed.Id, EnterpriseType.Poultry, "Broilers Dec", Today.AddDays(-30), 100);

        var chicks = await owner.PostAsJsonAsync("/api/v1/expenses", Expense(farm.Id, 20000, Today.AddDays(-29), "Seed", ExpenseScope.Cycle, cycleId: batch.Id), Json);
        Assert.True(chicks.IsSuccessStatusCode, await chicks.Content.ReadAsStringAsync());
        var feed = await FeedAsync(owner, farm.Id);
        await owner.PostAsJsonAsync("/api/v1/stock/movements", new CreateStockMovementRequest(null, feed.Id, Today.AddDays(-28), StockMovementKind.In, 1000, 40000, null, null, "Feed House", false), Json);
        (await owner.PostAsJsonAsync("/api/v1/stock/movements", new CreateStockMovementRequest(null, feed.Id, Today.AddDays(-5), StockMovementKind.Use, 500, null, batch.Id, null, null, false), Json)).EnsureSuccessStatusCode();
        await owner.PostAsJsonAsync("/api/v1/livestock/events", new { cycleId = batch.Id, date = Today.AddDays(-10), kind = "Death", count = 5 }, Json);
        (await owner.PostAsJsonAsync("/api/v1/sales", new CreateSaleRequest(null, batch.Id, Today, "Broiler", 200, "kg", 150, "Karim", 30000), Json)).EnsureSuccessStatusCode();

        var row = (await BatchesAsync(owner, farm.Id)).Single();
        Assert.Equal(100, row.Started);
        Assert.Equal(95, row.Current);
        Assert.Equal(5, row.Deaths);
        Assert.Equal(5m, row.MortalityPercent);
        Assert.Equal(500m, row.FeedKg);
        Assert.Equal(200m, row.KgSold);
        Assert.Equal(2.5m, row.FeedConversion);
        Assert.Equal(30000m, row.Revenue);
        Assert.True(row.TotalCost >= 20000m);
        Assert.NotNull(row.CostPerKg);
        Assert.Equal(decimal.Round(row.TotalCost / 200m, 2), row.CostPerKg);
        var main = row.Outputs.First();
        Assert.True(main.IsMain);
        Assert.Equal("Broiler", main.Product);
    }

    [Fact]
    public async Task A_batch_with_no_feed_records_or_sales_shows_blanks_not_zeros()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var shed = await CreateUnitAsync(owner, farm.Id, "Shed 1", UnitType.Shed);
        await StartCycleAsync(owner, shed.Id, EnterpriseType.Poultry, "New batch", Today.AddDays(-3), 50);

        var row = (await BatchesAsync(owner, farm.Id)).Single();
        Assert.Null(row.FeedConversion);
        Assert.Null(row.CostPerKg);
        Assert.Equal(0m, row.MortalityPercent);
    }

    [Fact]
    public async Task A_layer_flock_shows_the_cost_of_each_egg_from_collections()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var shed = await CreateUnitAsync(owner, farm.Id, "Layer shed", UnitType.Shed);
        var flock = await StartCycleAsync(owner, shed.Id, EnterpriseType.Poultry, "Layers", Today.AddDays(-10), 200);
        await AddExpenseAsync(owner, Expense(farm.Id, 3000, Today.AddDays(-9), "Feed", ExpenseScope.Cycle, cycleId: flock.Id));
        (await owner.PostAsJsonAsync("/api/v1/collections",
            new CreateCollectionRequest(null, farm.Id, flock.Id, Today.AddDays(-1), CollectionKind.Eggs, "Eggs", 600, "piece", null, null, null, null), Json)).EnsureSuccessStatusCode();

        var row = (await BatchesAsync(owner, farm.Id)).Single();
        var eggs = row.Outputs.Single(o => o.Product == "Eggs");
        Assert.True(eggs.IsMain);
        Assert.Equal(600m, eggs.Quantity);
        Assert.Equal(decimal.Round(row.TotalCost / 600m, 2), eggs.CostPerUnit);
    }

    [Fact]
    public async Task Workers_cannot_open_the_report_and_another_business_cannot_see_the_farm()
    {
        var owner = await OwnerAsync();
        var worker = await MemberAsync(owner, UserRole.Worker);
        var farm = await CreateFarmAsync(owner);
        var other = await OwnerAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await worker.GetAsync($"/api/v1/reports/batch-performance?farmId={farm.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/v1/reports/batch-performance?farmId={farm.Id}")).StatusCode);
    }
}
