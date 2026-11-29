using System.Net;
using System.Net.Http.Json;
using FarmOps.Application.Common;
using FarmOps.Application.Features.Cycles;
using FarmOps.Application.Features.Expenses;
using FarmOps.Domain.Enums;

namespace FarmOps.Tests.Integration;

public sealed class CycleAndExpenseTests(ApiFactory factory) : ApiTestBase(factory)
{
    private static readonly DateOnly Start = new(2026, 6, 1);

    [Fact]
    public async Task A_unit_runs_one_active_cycle_per_enterprise_type()
    {
        var client = await OwnerAsync();
        var farm = await CreateFarmAsync(client);
        var pond = await CreateUnitAsync(client, farm.Id, "Pond 1");

        var fish = await StartCycleAsync(client, pond.Id, EnterpriseType.Fish, "Fish A", Start);

        var duplicate = await client.PostAsJsonAsync("/api/v1/cycles",
            new StartCycleRequest(pond.Id, EnterpriseType.Fish, "Fish B", Start, null), Json);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        // Integrated farming: ducks and fish can share a pond.
        var ducks = await client.PostAsJsonAsync("/api/v1/cycles",
            new StartCycleRequest(pond.Id, EnterpriseType.Poultry, "Ducks", Start, null), Json);
        Assert.Equal(HttpStatusCode.Created, ducks.StatusCode);

        var close = await client.PostAsJsonAsync($"/api/v1/cycles/{fish.Id}/close", new CloseCycleRequest(Start.AddDays(60)), Json);
        Assert.Equal(CycleStatus.Closed, (await ReadAsync<CycleDto>(close)).Status);

        var next = await client.PostAsJsonAsync("/api/v1/cycles",
            new StartCycleRequest(pond.Id, EnterpriseType.Fish, "Fish B", Start.AddDays(61), null), Json);
        Assert.Equal(HttpStatusCode.Created, next.StatusCode);
    }

    [Fact]
    public async Task Closing_rules_and_archive_rules_are_enforced()
    {
        var client = await OwnerAsync();
        var farm = await CreateFarmAsync(client);
        var unit = await CreateUnitAsync(client, farm.Id, "Shed 1", UnitType.Shed);
        var cycle = await StartCycleAsync(client, unit.Id, EnterpriseType.Poultry, "Batch 1", Start, 1000);

        var before = await client.PostAsJsonAsync($"/api/v1/cycles/{cycle.Id}/close", new CloseCycleRequest(Start.AddDays(-1)), Json);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, before.StatusCode);

        var archiveBusy = await client.PostAsync($"/api/v1/units/{unit.Id}/archive", null);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, archiveBusy.StatusCode);

        await client.PostAsJsonAsync($"/api/v1/cycles/{cycle.Id}/close", new CloseCycleRequest(Start.AddDays(40)), Json);
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await client.PostAsJsonAsync($"/api/v1/cycles/{cycle.Id}/close", new CloseCycleRequest(Start.AddDays(41)), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"/api/v1/units/{unit.Id}/archive", null)).StatusCode);

        var hidden = await ReadAsync<List<FarmOps.Application.Features.Farms.UnitDto>>(await client.GetAsync("/api/v1/units"));
        Assert.Empty(hidden);
    }

    [Fact]
    public async Task Expense_validation_and_scope_rules()
    {
        var client = await OwnerAsync();
        var farm = await CreateFarmAsync(client);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/expenses", Expense(farm.Id, 0, Start), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/expenses", Expense(farm.Id, 10, Start, category: "Banana"), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await client.PostAsJsonAsync("/api/v1/expenses", Expense(farm.Id, 10, Start, scope: ExpenseScope.Unit), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await client.PostAsJsonAsync("/api/v1/expenses", Expense(farm.Id, 10.005m, Start), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync("/api/v1/expenses", Expense(farm.Id, 10, Start, from: Start, to: Start.AddDays(900)), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await client.PostAsJsonAsync("/api/v1/expenses", Expense(farm.Id, 10, Start, from: Start.AddDays(5), to: Start), Json)).StatusCode);
    }

    [Fact]
    public async Task Expense_ids_make_entry_idempotent_and_adjustments_are_append_only()
    {
        var client = await OwnerAsync();
        var farm = await CreateFarmAsync(client);

        var id = Guid.CreateVersion7();
        var first = await AddExpenseAsync(client, Expense(farm.Id, 3000, Start, id: id));
        var replay = await AddExpenseAsync(client, Expense(farm.Id, 3000, Start, id: id));
        Assert.Equal(first.Id, replay.Id);

        var adjust = await client.PostAsJsonAsync($"/api/v1/expenses/{first.Id}/adjust", new AdjustExpenseRequest(null, -500, "Supplier refund"), Json);
        Assert.Equal(HttpStatusCode.Created, adjust.StatusCode);
        var adjustment = await ReadAsync<ExpenseDto>(adjust);
        Assert.Equal(-500m, adjustment.Amount);
        Assert.Equal(first.Id, adjustment.AdjustsId);

        var list = await ReadAsync<PagedResult<ExpenseDto>>(await client.GetAsync("/api/v1/expenses"));
        Assert.Equal(2, list.TotalCount);
        Assert.Equal(2500m, list.Items.Sum(e => e.Amount));

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/v1/expenses/{first.Id}/adjust", new AdjustExpenseRequest(null, 0, null), Json)).StatusCode);
        Assert.False((await client.DeleteAsync($"/api/v1/expenses/{first.Id}")).IsSuccessStatusCode);
    }

    [Fact]
    public async Task Allocation_endpoint_explains_the_split_and_sums_to_the_expense()
    {
        var client = await OwnerAsync();
        var farm = await CreateFarmAsync(client);
        var pond = await CreateUnitAsync(client, farm.Id, "Pond 1");
        var shed = await CreateUnitAsync(client, farm.Id, "Shed 1", UnitType.Shed);
        await StartCycleAsync(client, pond.Id, EnterpriseType.Fish, "Fish", Start);
        await StartCycleAsync(client, shed.Id, EnterpriseType.Poultry, "Broilers", Start.AddDays(15));

        var electricity = await AddExpenseAsync(client, Expense(farm.Id, 3000, Start.AddDays(29), from: Start, to: Start.AddDays(29)));
        var allocation = await ReadAsync<ExpenseAllocationDto>(await client.GetAsync($"/api/v1/expenses/{electricity.Id}/allocation"));

        Assert.Equal(3000m, allocation.AllocatedTotal);
        Assert.Equal(2250m, allocation.Lines.Single(l => l.CycleName == "Fish").Amount);
        Assert.Equal(750m, allocation.Lines.Single(l => l.CycleName == "Broilers").Amount);
        Assert.Contains("30 days", allocation.Explanation);

        var pump = await AddExpenseAsync(client, Expense(farm.Id, 20000, Start, "Equipment", nature: ExpenseNature.Capital));
        var capital = await ReadAsync<ExpenseAllocationDto>(await client.GetAsync($"/api/v1/expenses/{pump.Id}/allocation"));
        Assert.Empty(capital.Lines);
        Assert.Contains("not charged", capital.Explanation);
    }

    [Fact]
    public async Task Expense_list_filters_and_pages()
    {
        var client = await OwnerAsync();
        var farm = await CreateFarmAsync(client);
        for (var i = 0; i < 5; i++)
            await AddExpenseAsync(client, Expense(farm.Id, 100 + i, Start.AddDays(i), i % 2 == 0 ? "Feed" : "Fuel"));

        var feed = await ReadAsync<PagedResult<ExpenseDto>>(await client.GetAsync("/api/v1/expenses?category=Feed"));
        Assert.Equal(3, feed.TotalCount);

        var window = await ReadAsync<PagedResult<ExpenseDto>>(await client.GetAsync($"/api/v1/expenses?from={Start.AddDays(1):yyyy-MM-dd}&to={Start.AddDays(2):yyyy-MM-dd}"));
        Assert.Equal(2, window.TotalCount);

        var page = await ReadAsync<PagedResult<ExpenseDto>>(await client.GetAsync("/api/v1/expenses?page=2&pageSize=2"));
        Assert.Equal(2, page.Items.Count);
        Assert.Equal(5, page.TotalCount);
    }

    [Fact]
    public async Task Categories_are_listed_in_both_languages()
    {
        var client = await OwnerAsync();
        var categories = await ReadAsync<List<ExpenseCategoryDto>>(await client.GetAsync("/api/v1/expense-categories"));
        Assert.Contains(categories, c => c is { Key: "Electricity", Bangla: "বিদ্যুৎ" });
    }
}
