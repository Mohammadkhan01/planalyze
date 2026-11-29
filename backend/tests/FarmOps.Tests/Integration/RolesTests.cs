using System.Net;
using System.Net.Http.Json;
using FarmOps.Application.Features.Farms;
using FarmOps.Application.Features.Users;
using FarmOps.Domain.Enums;

namespace FarmOps.Tests.Integration;

public sealed class RolesTests(ApiFactory factory) : ApiTestBase(factory)
{
    [Fact]
    public async Task Worker_can_read_structure_but_not_money_or_manage_anything()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        await CreateUnitAsync(owner, farm.Id, "Pond 1");
        var worker = await MemberAsync(owner, UserRole.Worker);

        Assert.Equal(HttpStatusCode.OK, (await worker.GetAsync("/api/v1/farms")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await worker.GetAsync("/api/v1/units")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await worker.GetAsync("/api/v1/cycles")).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await worker.GetAsync("/api/v1/expenses")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await worker.GetAsync("/api/v1/sales")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await worker.GetAsync($"/api/v1/reports/farm-pnl?farmId={farm.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await worker.PostAsJsonAsync("/api/v1/ai/expense-draft", new { text = "paid 100 for feed" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await worker.PostAsJsonAsync("/api/v1/farms", new FarmRequest("X", null), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await worker.GetAsync("/api/v1/users")).StatusCode);
    }

    [Fact]
    public async Task Manager_can_manage_structure_and_finance_but_not_users()
    {
        var owner = await OwnerAsync();
        var manager = await MemberAsync(owner, UserRole.Manager);

        var farm = await CreateFarmAsync(manager, "Manager farm");
        Assert.Equal(HttpStatusCode.OK, (await manager.GetAsync($"/api/v1/reports/farm-pnl?farmId={farm.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/v1/users")).StatusCode);

        // Same business: the owner sees what the manager created.
        Assert.Single(await ReadAsync<List<FarmDto>>(await owner.GetAsync("/api/v1/farms")));
    }

    [Fact]
    public async Task Owner_cannot_create_a_second_owner_or_duplicate_email()
    {
        var owner = await OwnerAsync();

        var second = await owner.PostAsJsonAsync("/api/v1/users", new CreateUserRequest("x@example.com", "Second", Password, UserRole.Owner), Json);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, second.StatusCode);

        var email = $"dup-{Guid.NewGuid():N}@example.com";
        Assert.Equal(HttpStatusCode.Created, (await owner.PostAsJsonAsync("/api/v1/users", new CreateUserRequest(email, "Alpha", Password, UserRole.Worker), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync("/api/v1/users", new CreateUserRequest(email, "Bravo", Password, UserRole.Worker), Json)).StatusCode);
    }
}
