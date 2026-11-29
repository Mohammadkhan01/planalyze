using System.Net;
using System.Net.Http.Json;
using FarmOps.Application.Common;
using FarmOps.Application.Features.Buyers;
using FarmOps.Application.Features.Expenses;
using FarmOps.Application.Features.Livestock;
using FarmOps.Application.Features.Stock;
using FarmOps.Application.Features.Wages;
using FarmOps.Domain.Enums;

namespace FarmOps.Tests.Integration;

public sealed class LivestockStockWagesTests(ApiFactory factory) : ApiTestBase(factory)
{
    private static DateOnly Today => TestClock.Today;

    private static async Task<List<ExpenseDto>> ExpensesAsync(HttpClient client) =>
        (await ReadAsync<PagedResult<ExpenseDto>>(await client.GetAsync("/api/v1/expenses?pageSize=100"))).Items.ToList();

    private static Task<HttpResponseMessage> Event(HttpClient c, Guid cycleId, LivestockEventKind kind, int count, decimal? rate = null, string? buyer = null, decimal? received = null, Guid? id = null) =>
        c.PostAsJsonAsync("/api/v1/livestock/events", new CreateLivestockEventRequest(id, cycleId, Today, kind, count, null, buyer, rate, received), Json);

    private static async Task<(FarmOps.Application.Features.Farms.FarmDto Farm, FarmOps.Application.Features.Cycles.CycleDto Cycle)> HerdAsync(HttpClient owner, decimal head = 20)
    {
        var farm = await CreateFarmAsync(owner);
        var shed = await CreateUnitAsync(owner, farm.Id, "Goat shed", UnitType.Shed);
        var cycle = await StartCycleAsync(owner, shed.Id, EnterpriseType.Goat, "Goats", Today.AddDays(-30), head);
        return (farm, cycle);
    }

    [Fact]
    public async Task Head_count_follows_births_deaths_and_sales_and_never_goes_negative()
    {
        var owner = await OwnerAsync();
        var (farm, cycle) = await HerdAsync(owner, 10);

        Assert.Equal(HttpStatusCode.Created, (await Event(owner, cycle.Id, LivestockEventKind.Birth, 4)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Event(owner, cycle.Id, LivestockEventKind.Death, 2)).StatusCode);

        var over = await Event(owner, cycle.Id, LivestockEventKind.Lost, 50);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, over.StatusCode);

        var summary = (await ReadAsync<List<LivestockSummaryDto>>(await owner.GetAsync($"/api/v1/livestock/summary?farmId={farm.Id}"))).Single();
        Assert.Equal(10, summary.Started);
        Assert.Equal(12, summary.Current);
        Assert.Equal(2, summary.Deaths);
        Assert.Equal(14.3m, summary.MortalityPercent);
    }

    [Fact]
    public async Task A_priced_sale_creates_a_sale_the_buyer_owes_for_and_the_worker_never_sees_money()
    {
        var owner = await OwnerAsync();
        var worker = await MemberAsync(owner, UserRole.Worker);
        var (farm, cycle) = await HerdAsync(owner, 10);

        var sold = await Event(owner, cycle.Id, LivestockEventKind.Sold, 2, 15000, "Karim Bepary", 10000);
        Assert.Equal(HttpStatusCode.Created, sold.StatusCode);
        var entry = await ReadAsync<LivestockEventDto>(sold);
        Assert.Equal(30000, entry.Amount);

        var balances = await ReadAsync<List<BuyerBalanceDto>>(await owner.GetAsync($"/api/v1/buyers?farmId={farm.Id}"));
        Assert.Equal(20000, balances.Single().Due);

        var seen = (await ReadAsync<List<LivestockEventDto>>(await worker.GetAsync($"/api/v1/livestock/events?farmId={farm.Id}"))).Single();
        Assert.Null(seen.Amount);
        Assert.Null(seen.RatePerHead);
        Assert.False(seen.CanDelete);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await owner.DeleteAsync($"/api/v1/livestock/events/{entry.Id}")).StatusCode);
    }

    [Fact]
    public async Task Workers_can_log_a_death_and_a_retry_with_the_same_id_does_not_double_count()
    {
        var owner = await OwnerAsync();
        var worker = await MemberAsync(owner, UserRole.Worker);
        var (farm, cycle) = await HerdAsync(owner, 10);
        var id = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.Created, (await Event(worker, cycle.Id, LivestockEventKind.Death, 1, id: id)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Event(worker, cycle.Id, LivestockEventKind.Death, 1, id: id)).StatusCode);

        var summary = (await ReadAsync<List<LivestockSummaryDto>>(await worker.GetAsync($"/api/v1/livestock/summary?farmId={farm.Id}"))).Single();
        Assert.Equal(9, summary.Current);

        Assert.Equal(HttpStatusCode.Forbidden, (await worker.DeleteAsync($"/api/v1/livestock/events/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/v1/livestock/events/{id}")).StatusCode);
    }

    [Fact]
    public async Task Plain_events_reject_prices_and_vegetable_plots_have_no_head_count()
    {
        var owner = await OwnerAsync();
        var (farm, cycle) = await HerdAsync(owner, 10);
        Assert.Equal(HttpStatusCode.BadRequest, (await Event(owner, cycle.Id, LivestockEventKind.Death, 1, 100)).StatusCode);

        var plot = await CreateUnitAsync(owner, farm.Id, "Plot", UnitType.Plot);
        var veg = await StartCycleAsync(owner, plot.Id, EnterpriseType.Vegetable, "Tomato", Today.AddDays(-5));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Event(owner, veg.Id, LivestockEventKind.Death, 1)).StatusCode);
    }

    [Fact]
    public async Task Livestock_is_private_to_the_business()
    {
        var alice = await OwnerAsync();
        var bob = await OwnerAsync();
        var (_, cycle) = await HerdAsync(alice, 10);
        Assert.Equal(HttpStatusCode.NotFound, (await Event(bob, cycle.Id, LivestockEventKind.Death, 1)).StatusCode);
    }

    private static async Task<StockItemDto> AddItemAsync(HttpClient c, Guid farmId, string name = "Goat feed", decimal reorder = 10)
    {
        var response = await c.PostAsJsonAsync("/api/v1/stock/items", new StockItemRequest(null, farmId, name, StockCategory.Feed, "kg", reorder), Json);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ReadAsync<StockItemDto>(response);
    }

    private static Task<HttpResponseMessage> Move(HttpClient c, Guid itemId, StockMovementKind kind, decimal qty, decimal? cost = null, bool asExpense = true, Guid? id = null) =>
        c.PostAsJsonAsync("/api/v1/stock/movements", new CreateStockMovementRequest(id, itemId, Today, kind, qty, cost, null, null, "Rahim Feeds", asExpense), Json);

    [Fact]
    public async Task Buying_stock_books_an_expense_and_using_it_cannot_go_below_zero()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var item = await AddItemAsync(owner, farm.Id);

        Assert.Equal(HttpStatusCode.Created, (await Move(owner, item.Id, StockMovementKind.In, 100, 5000)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Move(owner, item.Id, StockMovementKind.Use, 30)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Move(owner, item.Id, StockMovementKind.Use, 100)).StatusCode);

        var items = await ReadAsync<List<StockItemDto>>(await owner.GetAsync($"/api/v1/stock/items?farmId={farm.Id}"));
        Assert.Equal(70, items.Single().Balance);

        var expense = Assert.Single(await ExpensesAsync(owner));
        Assert.Equal(5000, expense.Amount);
        Assert.Equal("Feed", expense.Category);
    }

    [Fact]
    public async Task A_purchase_can_skip_the_expense_and_a_retry_does_not_add_stock_twice()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var item = await AddItemAsync(owner, farm.Id);
        var id = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.Created, (await Move(owner, item.Id, StockMovementKind.In, 40, 2000, asExpense: false, id: id)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Move(owner, item.Id, StockMovementKind.In, 40, 2000, asExpense: false, id: id)).StatusCode);

        Assert.Empty(await ExpensesAsync(owner));
        var items = await ReadAsync<List<StockItemDto>>(await owner.GetAsync($"/api/v1/stock/items?farmId={farm.Id}"));
        Assert.Equal(40, items.Single().Balance);
    }

    [Fact]
    public async Task Workers_only_record_use_and_never_see_costs()
    {
        var owner = await OwnerAsync();
        var worker = await MemberAsync(owner, UserRole.Worker);
        var farm = await CreateFarmAsync(owner);
        var item = await AddItemAsync(owner, farm.Id);
        await Move(owner, item.Id, StockMovementKind.In, 50, 2500);

        Assert.Equal(HttpStatusCode.Forbidden, (await worker.PostAsJsonAsync("/api/v1/stock/items", new StockItemRequest(null, farm.Id, "Salt", StockCategory.Other, "kg", 0), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Move(worker, item.Id, StockMovementKind.In, 10, 100)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Move(worker, item.Id, StockMovementKind.Use, 5)).StatusCode);

        var history = await ReadAsync<List<StockMovementDto>>(await worker.GetAsync($"/api/v1/stock/movements?farmId={farm.Id}"));
        Assert.All(history, m => Assert.Null(m.TotalCost));
    }

    [Fact]
    public async Task Low_stock_is_flagged_and_stock_is_private_to_the_business()
    {
        var alice = await OwnerAsync();
        var bob = await OwnerAsync();
        var farm = await CreateFarmAsync(alice);
        var item = await AddItemAsync(alice, farm.Id, reorder: 20);
        await Move(alice, item.Id, StockMovementKind.In, 15);

        var items = await ReadAsync<List<StockItemDto>>(await alice.GetAsync($"/api/v1/stock/items?farmId={farm.Id}"));
        Assert.True(items.Single().IsLow);
        Assert.Equal(HttpStatusCode.NotFound, (await Move(bob, item.Id, StockMovementKind.Use, 1)).StatusCode);
    }

    private static async Task<EmployeeDto> AddEmployeeAsync(HttpClient c, Guid farmId, decimal wage = 500)
    {
        var response = await c.PostAsJsonAsync("/api/v1/wages/employees", new EmployeeRequest(null, farmId, "Abdul", "017", wage), Json);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ReadAsync<EmployeeDto>(response);
    }

    [Fact]
    public async Task Attendance_earns_wages_and_payments_reduce_the_balance_and_book_a_labor_expense()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var emp = await AddEmployeeAsync(owner, farm.Id, 500);

        foreach (var (days, status) in new[] { (1, AttendanceStatus.Present), (2, AttendanceStatus.Present), (3, AttendanceStatus.HalfDay), (4, AttendanceStatus.Absent) })
            Assert.Equal(HttpStatusCode.OK, (await owner.PutAsJsonAsync("/api/v1/wages/attendance", new SetAttendanceRequest(emp.Id, Today.AddDays(-days), status), Json)).StatusCode);

        var pay = await owner.PostAsJsonAsync("/api/v1/wages/payments", new WagePaymentRequest(null, emp.Id, Today, 600, WagePaymentKind.Salary, null), Json);
        Assert.Equal(HttpStatusCode.Created, pay.StatusCode);

        var statement = await ReadAsync<WageStatementDto>(await owner.GetAsync($"/api/v1/wages/employees/{emp.Id}/statement"));
        Assert.Equal(650, statement.Balance);

        var expense = Assert.Single(await ExpensesAsync(owner));
        Assert.Equal("Labor", expense.Category);
        Assert.Equal(600, expense.Amount);
    }

    [Fact]
    public async Task A_raise_does_not_change_the_pay_for_days_already_worked()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var emp = await AddEmployeeAsync(owner, farm.Id, 500);
        await owner.PutAsJsonAsync("/api/v1/wages/attendance", new SetAttendanceRequest(emp.Id, Today.AddDays(-1), AttendanceStatus.Present), Json);

        Assert.Equal(HttpStatusCode.OK, (await owner.PutAsJsonAsync($"/api/v1/wages/employees/{emp.Id}", new EmployeeUpdateRequest("Abdul", "017", 800), Json)).StatusCode);
        await owner.PutAsJsonAsync("/api/v1/wages/attendance", new SetAttendanceRequest(emp.Id, Today, AttendanceStatus.Present), Json);

        var statement = await ReadAsync<WageStatementDto>(await owner.GetAsync($"/api/v1/wages/employees/{emp.Id}/statement"));
        Assert.Equal(1300, statement.Balance);
    }

    [Fact]
    public async Task Wages_are_for_owner_and_manager_only_and_private_to_the_business()
    {
        var alice = await OwnerAsync();
        var bob = await OwnerAsync();
        var worker = await MemberAsync(alice, UserRole.Worker);
        var manager = await MemberAsync(alice, UserRole.Manager);
        var farm = await CreateFarmAsync(alice);
        var emp = await AddEmployeeAsync(alice, farm.Id);

        Assert.Equal(HttpStatusCode.Forbidden, (await worker.GetAsync($"/api/v1/wages/employees?farmId={farm.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await manager.GetAsync($"/api/v1/wages/employees?farmId={farm.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/v1/wages/employees/{emp.Id}/statement")).StatusCode);
    }
}
