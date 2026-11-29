using System.Net;
using System.Net.Http.Json;
using System.Text;
using FarmOps.Application.Features.Alerts;
using FarmOps.Application.Features.Buyers;
using FarmOps.Application.Features.Cycles;
using FarmOps.Application.Features.Livestock;
using FarmOps.Application.Features.Routine;
using FarmOps.Application.Features.Sales;
using FarmOps.Application.Features.Stock;
using FarmOps.Domain.Enums;

namespace FarmOps.Tests.Integration;

public sealed class AlertsBuyersExportsTests(ApiFactory factory) : ApiTestBase(factory)
{
    private static DateOnly Today => TestClock.Today;

    private static async Task<List<AlertDto>> AlertsAsync(HttpClient c, Guid farmId) =>
        await ReadAsync<List<AlertDto>>(await c.GetAsync($"/api/v1/alerts?farmId={farmId}"));

    private static async Task<CycleDto> GoatsAsync(HttpClient owner, Guid farmId, decimal head = 10, DateOnly? expectedEnd = null)
    {
        var shed = await CreateUnitAsync(owner, farmId, "Shed", UnitType.Shed);
        var response = await owner.PostAsJsonAsync("/api/v1/cycles",
            new StartCycleRequest(shed.Id, EnterpriseType.Goat, "Goats", Today.AddDays(-60), head, expectedEnd), Json);
        response.EnsureSuccessStatusCode();
        return await ReadAsync<CycleDto>(response);
    }

    private static Task<HttpResponseMessage> Sell(HttpClient c, Guid cycleId, DateOnly date, string? buyer, decimal paid = 0) =>
        c.PostAsJsonAsync("/api/v1/sales", new CreateSaleRequest(null, cycleId, date, "Goat", 1, "head", 10000, buyer, paid), Json);

    [Fact]
    public async Task Alerts_flag_missed_jobs_deaths_low_stock_and_overdue_cycles()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var cycle = await GoatsAsync(owner, farm.Id, 10, Today.AddDays(-3));

        var task = await ReadAsync<RoutineTaskDto>(await owner.PostAsJsonAsync("/api/v1/routine/tasks", new RoutineTaskRequest(farm.Id, "Early feeding", "00:00", "00:01"), Json));
        await owner.PostAsJsonAsync("/api/v1/livestock/events", new CreateLivestockEventRequest(null, cycle.Id, Today, LivestockEventKind.Death, 2, null, null, null, null), Json);
        var item = await ReadAsync<StockItemDto>(await owner.PostAsJsonAsync("/api/v1/stock/items", new StockItemRequest(null, farm.Id, "Feed", StockCategory.Feed, "kg", 10), Json));
        await owner.PostAsJsonAsync("/api/v1/stock/movements", new CreateStockMovementRequest(null, item.Id, Today, StockMovementKind.In, 5, null, null, null, null, false), Json);

        var alerts = await AlertsAsync(owner, farm.Id);
        var kinds = alerts.Select(a => a.Kind).ToList();
        Assert.Contains("routine-missed", kinds);
        Assert.Contains("mortality-high", kinds);
        Assert.Contains("stock-low", kinds);
        Assert.Contains("cycle-overdue", kinds);
        Assert.Equal("critical", alerts[0].Severity);

        await owner.PutAsJsonAsync($"/api/v1/routine/tasks/{task.Id}/completions/{Today:yyyy-MM-dd}", new CompletionRequest(true), Json);
        Assert.DoesNotContain(await AlertsAsync(owner, farm.Id), a => a.Kind == "routine-missed");
    }

    [Fact]
    public async Task Buyers_who_owe_after_a_week_are_flagged_for_owners_but_not_workers()
    {
        var owner = await OwnerAsync();
        var worker = await MemberAsync(owner, UserRole.Worker);
        var farm = await CreateFarmAsync(owner);
        var cycle = await GoatsAsync(owner, farm.Id);

        await Sell(owner, cycle.Id, Today.AddDays(-10), "Karim", 2000);
        await Sell(owner, cycle.Id, Today.AddDays(-1), "Salam", 0);

        var due = Assert.Single(await AlertsAsync(owner, farm.Id), a => a.Kind == "buyer-due");
        Assert.Equal("Karim", due.Subject);
        Assert.Equal(8000, due.Amount);
        Assert.Empty((await AlertsAsync(worker, farm.Id)).Where(a => a.Kind is "buyer-due" or "cycle-overdue" or "wages-due"));
    }

    [Fact]
    public async Task Duplicate_spellings_are_found_and_merged_into_one_balance()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var cycle = await GoatsAsync(owner, farm.Id);
        await Sell(owner, cycle.Id, Today.AddDays(-5), "Rahim Bepary", 0);
        await Sell(owner, cycle.Id, Today.AddDays(-3), "rahim", 0);
        await Sell(owner, cycle.Id, Today.AddDays(-2), "Jamal", 0);
        await owner.PostAsJsonAsync("/api/v1/buyers/payments", new BuyerPaymentRequest(null, farm.Id, "rahim", Today, 3000, null), Json);

        var groups = await ReadAsync<List<DuplicateBuyersDto>>(await owner.GetAsync($"/api/v1/buyers/duplicates?farmId={farm.Id}"));
        var group = Assert.Single(groups);
        Assert.Equal(2, group.Names.Count);

        var merged = await owner.PostAsJsonAsync("/api/v1/buyers/merge", new MergeBuyersRequest(farm.Id, "rahim", "Rahim Bepary"), Json);
        Assert.Equal(HttpStatusCode.OK, merged.StatusCode);
        Assert.Equal(2, await ReadAsync<int>(merged));

        var balances = await ReadAsync<List<BuyerBalanceDto>>(await owner.GetAsync($"/api/v1/buyers?farmId={farm.Id}"));
        Assert.Equal(2, balances.Count);
        Assert.Equal(17000, balances.Single(b => b.Name == "Rahim Bepary").Due);
        Assert.Empty(await ReadAsync<List<DuplicateBuyersDto>>(await owner.GetAsync($"/api/v1/buyers/duplicates?farmId={farm.Id}")));
    }

    [Fact]
    public async Task Merging_is_blocked_for_workers_and_other_businesses()
    {
        var alice = await OwnerAsync();
        var bob = await OwnerAsync();
        var worker = await MemberAsync(alice, UserRole.Worker);
        var farm = await CreateFarmAsync(alice);
        var request = new MergeBuyersRequest(farm.Id, "a", "b");

        Assert.Equal(HttpStatusCode.Forbidden, (await worker.PostAsJsonAsync("/api/v1/buyers/merge", request, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PostAsJsonAsync("/api/v1/buyers/merge", request, Json)).StatusCode);
    }

    [Fact]
    public async Task Csv_exports_open_in_excel_and_cannot_carry_formulas()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var cycle = await GoatsAsync(owner, farm.Id);
        await Sell(owner, cycle.Id, Today.AddDays(-2), "=HYPERLINK(\"http://evil\")", 100);
        await Sell(owner, cycle.Id, Today.AddDays(-1), "Rahim, the \"big\" buyer", 0);

        var response = await owner.GetAsync($"/api/v1/exports/sales?farmId={farm.Id}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType!.MediaType);
        Assert.Contains("attachment", response.Content.Headers.ContentDisposition!.DispositionType);

        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        Assert.StartsWith("Date,Cycle,Product", text);
        Assert.Contains("'=HYPERLINK", text);
        Assert.Contains("\"Rahim, the \"\"big\"\" buyer\"", text);

        foreach (var path in new[] { "expenses", "collections", "buyers", "stock", "wages" })
            Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/api/v1/exports/{path}?farmId={farm.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/api/v1/exports/buyers/statement?farmId={farm.Id}&buyer=Rahim, the \"big\" buyer")).StatusCode);
    }

    [Fact]
    public async Task Exports_are_not_available_to_workers_or_other_businesses()
    {
        var alice = await OwnerAsync();
        var bob = await OwnerAsync();
        var worker = await MemberAsync(alice, UserRole.Worker);
        var farm = await CreateFarmAsync(alice);

        Assert.Equal(HttpStatusCode.Forbidden, (await worker.GetAsync($"/api/v1/exports/sales?farmId={farm.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/v1/exports/sales?farmId={farm.Id}")).StatusCode);
    }
}
