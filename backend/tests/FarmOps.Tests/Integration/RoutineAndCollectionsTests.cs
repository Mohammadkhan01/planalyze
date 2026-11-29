using System.Net;
using System.Net.Http.Json;
using FarmOps.Application.Features.Buyers;
using FarmOps.Application.Features.Collections;
using FarmOps.Application.Features.Routine;
using FarmOps.Application.Features.Sales;
using FarmOps.Domain.Enums;

namespace FarmOps.Tests.Integration;

public sealed class RoutineAndCollectionsTests(ApiFactory factory) : ApiTestBase(factory)
{
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(6));

    private static async Task<RoutineTaskDto> AddTaskAsync(HttpClient client, Guid farmId, string title = "Clean the sheds", string start = "06:00", string end = "08:00")
    {
        var response = await client.PostAsJsonAsync("/api/v1/routine/tasks", new RoutineTaskRequest(farmId, title, start, end), Json);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ReadAsync<RoutineTaskDto>(response);
    }

    private static Task<HttpResponseMessage> Tick(HttpClient client, Guid taskId, DateOnly date, bool done) =>
        client.PutAsJsonAsync($"/api/v1/routine/tasks/{taskId}/completions/{date:yyyy-MM-dd}", new CompletionRequest(done), Json);

    [Fact]
    public async Task Manager_builds_the_routine_and_the_worker_ticks_tasks_off()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var worker = await MemberAsync(owner, UserRole.Worker);
        var clean = await AddTaskAsync(owner, farm.Id);
        await AddTaskAsync(owner, farm.Id, "Cut grass", "08:00", "09:00");

        Assert.Equal(HttpStatusCode.Forbidden,
            (await worker.PostAsJsonAsync("/api/v1/routine/tasks", new RoutineTaskRequest(farm.Id, "Nap", "13:00", "14:00"), Json)).StatusCode);

        var before = await ReadAsync<RoutineDayDto>(await worker.GetAsync($"/api/v1/routine/day?farmId={farm.Id}"));
        Assert.Equal(2, before.Total);
        Assert.Equal(0, before.Done);
        Assert.Equal(["Clean the sheds", "Cut grass"], before.Items.Select(i => i.Title));

        Assert.Equal(HttpStatusCode.OK, (await Tick(worker, clean.Id, Today, true)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Tick(worker, clean.Id, Today, true)).StatusCode);

        var after = await ReadAsync<RoutineDayDto>(await owner.GetAsync($"/api/v1/routine/day?farmId={farm.Id}"));
        Assert.Equal(1, after.Done);
        var done = after.Items.Single(i => i.Done);
        Assert.Equal("Team Member", done.DoneBy);
        Assert.NotNull(done.DoneAtUtc);

        await Tick(worker, clean.Id, Today, false);
        var undone = await ReadAsync<RoutineDayDto>(await owner.GetAsync($"/api/v1/routine/day?farmId={farm.Id}"));
        Assert.Equal(0, undone.Done);
    }

    [Fact]
    public async Task Ticking_is_limited_to_today_and_yesterday_and_to_real_tasks()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var task = await AddTaskAsync(owner, farm.Id);

        Assert.Equal(HttpStatusCode.BadRequest, (await Tick(owner, task.Id, Today.AddDays(1), true)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Tick(owner, task.Id, Today.AddDays(-3), true)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Tick(owner, task.Id, Today.AddDays(-1), true)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Tick(owner, Guid.NewGuid(), Today, true)).StatusCode);

        var other = await OwnerAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await Tick(other, task.Id, Today, true)).StatusCode);
    }

    [Fact]
    public async Task Task_times_are_validated_and_retired_tasks_leave_the_day()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);

        Assert.Equal(HttpStatusCode.BadRequest,
            (await owner.PostAsJsonAsync("/api/v1/routine/tasks", new RoutineTaskRequest(farm.Id, "Bad", "6am", "08:00"), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await owner.PostAsJsonAsync("/api/v1/routine/tasks", new RoutineTaskRequest(farm.Id, "Backwards", "09:00", "08:00"), Json)).StatusCode);

        var task = await AddTaskAsync(owner, farm.Id);
        var updated = await owner.PutAsJsonAsync($"/api/v1/routine/tasks/{task.Id}", new RoutineTaskUpdateRequest("Clean sheds well", "06:30", "08:00"), Json);
        Assert.Equal("06:30", (await ReadAsync<RoutineTaskDto>(updated)).Start);

        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/v1/routine/tasks/{task.Id}")).StatusCode);
        var day = await ReadAsync<RoutineDayDto>(await owner.GetAsync($"/api/v1/routine/day?farmId={farm.Id}"));
        Assert.Empty(day.Items);
    }

    [Fact]
    public async Task Starter_routine_is_created_once_and_history_is_for_managers()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var worker = await MemberAsync(owner, UserRole.Worker);

        var first = await owner.PostAsync($"/api/v1/routine/tasks/starter?farmId={farm.Id}", null);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(8, (await ReadAsync<List<RoutineTaskDto>>(first)).Count);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsync($"/api/v1/routine/tasks/starter?farmId={farm.Id}", null)).StatusCode);

        var history = await ReadAsync<List<RoutineHistoryDto>>(await owner.GetAsync($"/api/v1/routine/history?farmId={farm.Id}&days=7"));
        Assert.Equal(7, history.Count);
        Assert.All(history, h => Assert.Equal(8, h.Total));
        Assert.Equal(HttpStatusCode.Forbidden, (await worker.GetAsync($"/api/v1/routine/history?farmId={farm.Id}")).StatusCode);
    }

    private async Task<(HttpClient Owner, HttpClient Worker, Guid FarmId, Guid CycleId)> FarmWithCowsAsync()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var shed = await CreateUnitAsync(owner, farm.Id, "Cattle shed", UnitType.Herd);
        var cycle = await StartCycleAsync(owner, shed.Id, EnterpriseType.Cattle, "Dairy cows", Today.AddDays(-20), 6);
        return (owner, await MemberAsync(owner, UserRole.Worker), farm.Id, cycle.Id);
    }

    private static CreateCollectionRequest Milk(
        Guid farmId, Guid? cycleId, decimal liters, string? buyer = null, decimal? rate = null, decimal? received = null, Guid? id = null) =>
        new(id, farmId, cycleId, Today, CollectionKind.Milk, null, liters, null, null, buyer, rate, received);

    [Fact]
    public async Task Worker_records_eggs_and_vegetables_without_a_buyer()
    {
        var (_, worker, farmId, _) = await FarmWithCowsAsync();

        var eggs = await worker.PostAsJsonAsync("/api/v1/collections",
            new CreateCollectionRequest(null, farmId, null, Today, CollectionKind.Eggs, null, 96, null, null, null, null, null), Json);
        Assert.Equal(HttpStatusCode.Created, eggs.StatusCode);
        var eggDto = await ReadAsync<CollectionDto>(eggs);
        Assert.Equal(("Eggs", "pcs"), (eggDto.Product, eggDto.Unit));
        Assert.Null(eggDto.Amount);

        var veg = await worker.PostAsJsonAsync("/api/v1/collections",
            new CreateCollectionRequest(null, farmId, null, Today, CollectionKind.Vegetable, "Red spinach", 7.5m, null, "from plot A", null, null, null), Json);
        Assert.Equal(HttpStatusCode.Created, veg.StatusCode);
        Assert.Equal("kg", (await ReadAsync<CollectionDto>(veg)).Unit);

        var unnamed = await worker.PostAsJsonAsync("/api/v1/collections",
            new CreateCollectionRequest(null, farmId, null, Today, CollectionKind.Vegetable, " ", 3, null, null, null, null, null), Json);
        Assert.Equal(HttpStatusCode.BadRequest, unnamed.StatusCode);

        var list = await ReadAsync<CollectionListDto>(await worker.GetAsync($"/api/v1/collections?farmId={farmId}"));
        Assert.Equal(2, list.Items.Count);
        Assert.Contains(list.Totals, t => t is { Product: "Eggs", Quantity: 96 });

        var suggestions = await ReadAsync<CollectionSuggestionsDto>(await worker.GetAsync($"/api/v1/collections/suggestions?farmId={farmId}"));
        Assert.Contains("Red spinach", suggestions.Vegetables);
    }

    [Fact]
    public async Task Milk_handed_to_a_buyer_becomes_a_part_paid_sale_and_money_is_hidden_from_workers()
    {
        var (owner, worker, farmId, cycleId) = await FarmWithCowsAsync();

        var response = await worker.PostAsJsonAsync("/api/v1/collections", Milk(farmId, cycleId, 20, "Rahim Bepary", 70, 600), Json);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var forWorker = await ReadAsync<CollectionDto>(response);
        Assert.Equal("Rahim Bepary", forWorker.Buyer);
        Assert.Null(forWorker.Amount);
        Assert.Null(forWorker.Due);

        var sales = await ReadAsync<List<SaleDto>>(await owner.GetAsync($"/api/v1/sales?cycleId={cycleId}"));
        var sale = Assert.Single(sales);
        Assert.Equal((1400m, 600m, 800m), (sale.Amount, sale.PaidAmount, sale.Due));
        Assert.Equal("Milk", sale.Product);

        var ownerList = await ReadAsync<CollectionListDto>(await owner.GetAsync($"/api/v1/collections?farmId={farmId}"));
        var seen = Assert.Single(ownerList.Items);
        Assert.Equal((1400m, 600m, 800m), (seen.Amount, seen.Received, seen.Due));
    }

    [Fact]
    public async Task Sale_details_are_checked_before_anything_is_saved()
    {
        var (owner, worker, farmId, cycleId) = await FarmWithCowsAsync();

        Assert.Equal(HttpStatusCode.BadRequest,
            (await worker.PostAsJsonAsync("/api/v1/collections", Milk(farmId, null, 10, "Rahim", 70, 0), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await worker.PostAsJsonAsync("/api/v1/collections", Milk(farmId, cycleId, 10, "Rahim", null, 0), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await worker.PostAsJsonAsync("/api/v1/collections", Milk(farmId, cycleId, 10, "Rahim", 70, 701), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await worker.PostAsJsonAsync("/api/v1/collections", Milk(farmId, cycleId, 10, null, 70, 100), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await worker.PostAsJsonAsync("/api/v1/collections", Milk(farmId, Guid.NewGuid(), 10), Json)).StatusCode);

        var future = Milk(farmId, cycleId, 10) with { Date = Today.AddDays(2) };
        Assert.Equal(HttpStatusCode.BadRequest, (await worker.PostAsJsonAsync("/api/v1/collections", future, Json)).StatusCode);

        Assert.Empty(await ReadAsync<List<SaleDto>>(await owner.GetAsync("/api/v1/sales")));
        Assert.Empty((await ReadAsync<CollectionListDto>(await owner.GetAsync($"/api/v1/collections?farmId={farmId}"))).Items);
    }

    [Fact]
    public async Task Retrying_with_the_same_id_does_not_duplicate_the_entry_or_the_sale()
    {
        var (owner, worker, farmId, cycleId) = await FarmWithCowsAsync();
        var id = Guid.NewGuid();

        var first = await worker.PostAsJsonAsync("/api/v1/collections", Milk(farmId, cycleId, 12, "Rahim", 70, 200, id), Json);
        var second = await worker.PostAsJsonAsync("/api/v1/collections", Milk(farmId, cycleId, 12, "Rahim", 70, 200, id), Json);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);

        Assert.Single(await ReadAsync<List<SaleDto>>(await owner.GetAsync("/api/v1/sales")));
        Assert.Single((await ReadAsync<CollectionListDto>(await owner.GetAsync($"/api/v1/collections?farmId={farmId}"))).Items);
    }

    [Fact]
    public async Task Buyer_pays_the_rest_later_and_the_balance_follows()
    {
        var (owner, worker, farmId, cycleId) = await FarmWithCowsAsync();
        await worker.PostAsJsonAsync("/api/v1/collections", Milk(farmId, cycleId, 20, "Rahim Bepary", 70, 600), Json);
        await worker.PostAsJsonAsync("/api/v1/collections", Milk(farmId, cycleId, 10, "rahim bepary", 70, 0), Json);

        var before = Assert.Single(await ReadAsync<List<BuyerBalanceDto>>(await owner.GetAsync($"/api/v1/buyers?farmId={farmId}")));
        Assert.Equal((2, 2100m, 600m, 0m, 1500m), (before.Deals, before.TotalSold, before.PaidAtSale, before.PaidLater, before.Due));

        var payment = await worker.PostAsJsonAsync("/api/v1/buyers/payments",
            new BuyerPaymentRequest(Guid.NewGuid(), farmId, "RAHIM BEPARY", Today, 400, "Part of the bill"), Json);
        Assert.Equal(HttpStatusCode.Created, payment.StatusCode);

        var after = Assert.Single(await ReadAsync<List<BuyerBalanceDto>>(await owner.GetAsync($"/api/v1/buyers?farmId={farmId}")));
        Assert.Equal((400m, 1100m), (after.PaidLater, after.Due));

        var statement = await ReadAsync<BuyerStatementDto>(await owner.GetAsync($"/api/v1/buyers/statement?farmId={farmId}&buyer=Rahim%20Bepary"));
        Assert.Equal(1100m, statement.Due);
        Assert.Equal(["Sale", "Sale", "Payment"], statement.Lines.Select(l => l.Kind));
        Assert.Equal(1100m, statement.Lines[^1].DueAfter);
    }

    [Fact]
    public async Task Buyer_payments_are_idempotent_and_need_an_existing_buyer_and_only_finance_sees_balances()
    {
        var (owner, worker, farmId, cycleId) = await FarmWithCowsAsync();
        await worker.PostAsJsonAsync("/api/v1/collections", Milk(farmId, cycleId, 10, "Karim", 70, 0), Json);

        var id = Guid.NewGuid();
        var request = new BuyerPaymentRequest(id, farmId, "Karim", Today, 100, null);
        await worker.PostAsJsonAsync("/api/v1/buyers/payments", request, Json);
        await worker.PostAsJsonAsync("/api/v1/buyers/payments", request, Json);
        var balance = Assert.Single(await ReadAsync<List<BuyerBalanceDto>>(await owner.GetAsync($"/api/v1/buyers?farmId={farmId}")));
        Assert.Equal(100m, balance.PaidLater);

        Assert.Equal(HttpStatusCode.NotFound,
            (await worker.PostAsJsonAsync("/api/v1/buyers/payments", new BuyerPaymentRequest(null, farmId, "Nobody", Today, 50, null), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await worker.PostAsJsonAsync("/api/v1/buyers/payments", new BuyerPaymentRequest(null, farmId, "Karim", Today, 0, null), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await worker.GetAsync($"/api/v1/buyers?farmId={farmId}")).StatusCode);

        var stranger = await OwnerAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/v1/buyers?farmId={farmId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/v1/routine/day?farmId={farmId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/v1/collections?farmId={farmId}")).StatusCode);
    }
}
