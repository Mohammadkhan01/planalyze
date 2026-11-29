using System.Net;
using System.Net.Http.Json;
using FarmOps.Application.Common;
using FarmOps.Application.Features.Ai;
using FarmOps.Application.Features.Cycles;
using FarmOps.Application.Features.Expenses;
using FarmOps.Application.Features.Farms;
using FarmOps.Application.Features.Sales;
using FarmOps.Domain.Enums;

namespace FarmOps.Tests.Integration;

public sealed class TenantIsolationTests(ApiFactory factory) : ApiTestBase(factory)
{
    private static readonly DateOnly Start = new(2026, 6, 1);

    [Fact]
    public async Task One_tenant_can_never_read_or_touch_another_tenants_data()
    {
        var alice = await OwnerAsync();
        var bob = await OwnerAsync();

        var farm = await CreateFarmAsync(alice, "Alice farm");
        var unit = await CreateUnitAsync(alice, farm.Id, "Alice pond");
        var cycle = await StartCycleAsync(alice, unit.Id, EnterpriseType.Fish, "Alice fish", Start);
        var expense = await AddExpenseAsync(alice, Expense(farm.Id, 1000, Start));
        await alice.PostAsJsonAsync("/api/v1/sales",
            new CreateSaleRequest(null, cycle.Id, Start.AddDays(5), "Rui", 10, "kg", 100, null, 0), Json);

        Assert.Empty(await ReadAsync<List<FarmDto>>(await bob.GetAsync("/api/v1/farms")));
        Assert.Empty(await ReadAsync<List<UnitDto>>(await bob.GetAsync("/api/v1/units")));
        Assert.Empty(await ReadAsync<List<CycleDto>>(await bob.GetAsync("/api/v1/cycles")));
        Assert.Empty(await ReadAsync<List<SaleDto>>(await bob.GetAsync("/api/v1/sales")));
        Assert.Empty((await ReadAsync<PagedResult<ExpenseDto>>(await bob.GetAsync("/api/v1/expenses"))).Items);

        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/v1/cycles/{cycle.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/v1/cycles/{cycle.Id}/pnl")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/v1/expenses/{expense.Id}/allocation")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/v1/reports/farm-pnl?farmId={farm.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PostAsJsonAsync($"/api/v1/cycles/{cycle.Id}/close", new CloseCycleRequest(Start.AddDays(3)), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PutAsJsonAsync($"/api/v1/farms/{farm.Id}", new FarmRequest("Hijacked", null), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PostAsJsonAsync($"/api/v1/expenses/{expense.Id}/adjust", new AdjustExpenseRequest(null, -1, null), Json)).StatusCode);

        // Writing into another tenant's farm, unit or cycle is refused.
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PostAsJsonAsync("/api/v1/units", new UnitRequest(farm.Id, "Sneaky", UnitType.Pond, null), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PostAsJsonAsync("/api/v1/expenses", Expense(farm.Id, 5, Start), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PostAsJsonAsync("/api/v1/sales",
            new CreateSaleRequest(null, cycle.Id, Start.AddDays(2), "Rui", 1, "kg", 1, null, 0), Json)).StatusCode);

        // Alice's data is untouched.
        Assert.Equal("Alice farm", (await ReadAsync<List<FarmDto>>(await alice.GetAsync("/api/v1/farms"))).Single().Name);
    }

    [Fact]
    public async Task Client_generated_ids_cannot_collide_with_another_tenants_rows()
    {
        var alice = await OwnerAsync();
        var bob = await OwnerAsync();
        var aliceFarm = await CreateFarmAsync(alice);
        var bobFarm = await CreateFarmAsync(bob);

        var sharedId = Guid.CreateVersion7();
        await AddExpenseAsync(alice, Expense(aliceFarm.Id, 100, Start, id: sharedId));

        var clash = await bob.PostAsJsonAsync("/api/v1/expenses", Expense(bobFarm.Id, 999, Start, id: sharedId), Json);
        Assert.Equal(HttpStatusCode.Conflict, clash.StatusCode);
    }

    [Fact]
    public async Task Ai_draft_only_sees_the_callers_own_units()
    {
        var alice = await OwnerAsync();
        var bob = await OwnerAsync();
        var aliceFarm = await CreateFarmAsync(alice);
        var aliceUnit = await CreateUnitAsync(alice, aliceFarm.Id, "Secret lagoon");
        await CreateFarmAsync(bob);

        var text = "paid 500 for fence repair at Secret lagoon";
        var forBob = await ReadAsync<ExpenseDraftDto>(await bob.PostAsJsonAsync("/api/v1/ai/expense-draft", new ExpenseDraftRequest(text, "en"), Json));
        Assert.Null(forBob.UnitId);
        Assert.NotEqual(ExpenseScope.Unit, forBob.Scope);

        var forAlice = await ReadAsync<ExpenseDraftDto>(await alice.PostAsJsonAsync("/api/v1/ai/expense-draft", new ExpenseDraftRequest(text, "en"), Json));
        Assert.Equal(aliceUnit.Id, forAlice.UnitId);
    }
}
