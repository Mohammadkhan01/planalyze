using System.Net;
using System.Net.Http.Json;
using FarmOps.Application.Features.Accounts;
using FarmOps.Application.Features.Buyers;
using FarmOps.Application.Features.Expenses;
using FarmOps.Application.Features.Sales;
using FarmOps.Application.Features.Stock;
using FarmOps.Domain.Enums;

namespace FarmOps.Tests.Integration;

public sealed class SuppliersCashBookTests(ApiFactory factory) : ApiTestBase(factory)
{
    private static DateOnly Today => TestClock.Today;

    private static CreateExpenseRequest OnCredit(Guid farmId, decimal amount, decimal credit, string? vendor, DateOnly? date = null, Guid? accountId = null) =>
        Expense(farmId, amount, date ?? Today, "Feed") with { Vendor = vendor, OnCredit = credit, AccountId = accountId };

    private static async Task<List<SupplierBalanceDto>> BalancesAsync(HttpClient c, Guid farmId) =>
        await ReadAsync<List<SupplierBalanceDto>>(await c.GetAsync($"/api/v1/suppliers?farmId={farmId}"));

    private static Task<HttpResponseMessage> Pay(HttpClient c, Guid farmId, string supplier, decimal amount, Guid? accountId = null, Guid? id = null, DateOnly? date = null) =>
        c.PostAsJsonAsync("/api/v1/suppliers/payments", new SupplierPaymentRequest(id, farmId, supplier, date ?? Today, amount, accountId, null), Json);

    private static async Task<CashBookDto> BookAsync(HttpClient c, Guid farmId, Guid? accountId = null, DateOnly? from = null) =>
        await ReadAsync<CashBookDto>(await c.GetAsync($"/api/v1/cashbook?farmId={farmId}" + (accountId is null ? "" : $"&accountId={accountId}") + (from is null ? "" : $"&from={from:yyyy-MM-dd}")));

    private static async Task<AccountDto> AccountAsync(HttpClient c, Guid farmId, string name, MoneyAccountKind kind = MoneyAccountKind.Bank, decimal opening = 0, DateOnly? openingDate = null)
    {
        var response = await c.PostAsJsonAsync("/api/v1/cashbook/accounts", new CreateAccountRequest(null, farmId, name, kind, opening, openingDate ?? Today.AddDays(-20)), Json);
        response.EnsureSuccessStatusCode();
        return await ReadAsync<AccountDto>(response);
    }

    [Fact]
    public async Task Buying_on_credit_creates_a_debt_and_payments_clear_it()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        await AddExpenseAsync(owner, OnCredit(farm.Id, 10000, 6000, "Rahim Feeds"));

        var due = (await BalancesAsync(owner, farm.Id)).Single();
        Assert.Equal("Rahim Feeds", due.Name);
        Assert.Equal(6000m, due.Due);

        Assert.Equal(HttpStatusCode.Created, (await Pay(owner, farm.Id, "Rahim Feeds", 2500)).StatusCode);
        Assert.Equal(3500m, (await BalancesAsync(owner, farm.Id)).Single().Due);

        var statement = await ReadAsync<SupplierStatementDto>(await owner.GetAsync($"/api/v1/suppliers/statement?farmId={farm.Id}&supplier=Rahim%20Feeds"));
        Assert.Equal(3500m, statement.Due);
        Assert.Equal(2, statement.Lines.Count);
        Assert.Equal(3500m, statement.Lines[^1].DueAfter);
    }

    [Fact]
    public async Task A_credit_purchase_needs_a_supplier_and_cannot_owe_more_than_the_bill()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await owner.PostAsJsonAsync("/api/v1/expenses", OnCredit(farm.Id, 1000, 500, null), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await owner.PostAsJsonAsync("/api/v1/expenses", OnCredit(farm.Id, 1000, 1500, "Rahim"), Json)).StatusCode);
    }

    [Fact]
    public async Task A_payment_above_what_is_owed_is_refused_and_a_retry_does_not_pay_twice()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        await AddExpenseAsync(owner, OnCredit(farm.Id, 5000, 5000, "Rahim"));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Pay(owner, farm.Id, "Rahim", 5001)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Pay(owner, farm.Id, "Nobody", 10)).StatusCode);

        var id = Guid.NewGuid();
        (await Pay(owner, farm.Id, "Rahim", 2000, id: id)).EnsureSuccessStatusCode();
        (await Pay(owner, farm.Id, "Rahim", 2000, id: id)).EnsureSuccessStatusCode();
        Assert.Equal(3000m, (await BalancesAsync(owner, farm.Id)).Single().Due);
    }

    [Fact]
    public async Task What_was_owed_before_the_app_can_be_entered_once_and_shows_in_the_balance()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);

        (await owner.PostAsJsonAsync("/api/v1/suppliers/opening", new SupplierOpeningRequest(null, farm.Id, "Old Medicine Shop", Today.AddDays(-40), 8000, null), Json)).EnsureSuccessStatusCode();
        var row = (await BalancesAsync(owner, farm.Id)).Single();
        Assert.Equal(8000m, row.Opening);
        Assert.Equal(8000m, row.Due);

        (await Pay(owner, farm.Id, "Old Medicine Shop", 8000)).EnsureSuccessStatusCode();
        Assert.DoesNotContain(await BalancesAsync(owner, farm.Id), s => s.Due > 0);
    }

    [Fact]
    public async Task Stock_bought_partly_on_credit_owes_the_rest_to_the_supplier()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var item = await ReadAsync<StockItemDto>(await owner.PostAsJsonAsync("/api/v1/stock/items", new StockItemRequest(null, farm.Id, "Feed", StockCategory.Feed, "kg", 0), Json));

        var bought = await owner.PostAsJsonAsync("/api/v1/stock/movements",
            new CreateStockMovementRequest(null, item.Id, Today, StockMovementKind.In, 500, 20000, null, null, "Feed House", true, 5000), Json);
        bought.EnsureSuccessStatusCode();

        Assert.Equal(15000m, (await BalancesAsync(owner, farm.Id)).Single(s => s.Name == "Feed House").Due);
    }

    [Fact]
    public async Task Workers_cannot_see_what_the_farm_owes()
    {
        var owner = await OwnerAsync();
        var worker = await MemberAsync(owner, UserRole.Worker);
        var farm = await CreateFarmAsync(owner);

        Assert.Equal(HttpStatusCode.Forbidden, (await worker.GetAsync($"/api/v1/suppliers?farmId={farm.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await worker.GetAsync($"/api/v1/cashbook?farmId={farm.Id}")).StatusCode);
    }

    [Fact]
    public async Task The_cash_book_makes_a_cash_account_and_follows_sales_expenses_and_payments()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var shed = await CreateUnitAsync(owner, farm.Id, "Shed", UnitType.Shed);
        var goats = await StartCycleAsync(owner, shed.Id, EnterpriseType.Goat, "Goats", Today.AddDays(-20), 10);

        await AddExpenseAsync(owner, Expense(farm.Id, 1000, Today.AddDays(-2), "Electricity"));
        await owner.PostAsJsonAsync("/api/v1/sales", new CreateSaleRequest(null, goats.Id, Today.AddDays(-1), "Goat", 1, "head", 9000, "Karim", 4000), Json);
        await owner.PostAsJsonAsync("/api/v1/buyers/payments", new BuyerPaymentRequest(null, farm.Id, "Karim", Today, 2000, null, null), Json);
        await AddExpenseAsync(owner, OnCredit(farm.Id, 3000, 3000, "Rahim"));
        (await Pay(owner, farm.Id, "Rahim", 1000)).EnsureSuccessStatusCode();

        var book = await BookAsync(owner, farm.Id);
        var cash = Assert.Single(book.Accounts);
        Assert.True(cash.IsDefault);
        Assert.Equal(4000m + 2000m, book.TotalIn);
        Assert.Equal(1000m + 1000m, book.TotalOut);
        Assert.Equal(4000m, book.ClosingBalance);
        Assert.Equal(book.ClosingBalance, cash.Balance);
        Assert.Equal(book.ClosingBalance, book.Lines[^1].Balance);
        Assert.Contains(book.Lines, l => l.Kind == "Supplier payment" && l.MoneyOut == 1000m);
        Assert.DoesNotContain(book.Lines, l => l.MoneyOut == 3000m);
    }

    [Fact]
    public async Task Money_in_a_bank_account_stays_apart_from_cash_and_transfers_move_it()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var bank = await AccountAsync(owner, farm.Id, "City Bank", MoneyAccountKind.Bank, 50000);
        await AddExpenseAsync(owner, Expense(farm.Id, 1200, Today, "Electricity") with { AccountId = bank.Id });

        var all = await BookAsync(owner, farm.Id);
        Assert.Equal(2, all.Accounts.Count);
        Assert.Equal(48800m, all.Accounts.Single(a => a.Id == bank.Id).Balance);
        Assert.Equal(0m, all.Accounts.Single(a => a.IsDefault).Balance);

        var cash = all.Accounts.Single(a => a.IsDefault);
        (await owner.PostAsJsonAsync("/api/v1/cashbook/entries",
            new AccountEntryRequest(null, farm.Id, bank.Id, cash.Id, Today, AccountEntryKind.Transfer, 10000, "Cash for the week"), Json)).EnsureSuccessStatusCode();

        var after = await BookAsync(owner, farm.Id);
        Assert.Equal(38800m, after.Accounts.Single(a => a.Id == bank.Id).Balance);
        Assert.Equal(10000m, after.Accounts.Single(a => a.IsDefault).Balance);
        Assert.Equal(48800m, after.Accounts.Sum(a => a.Balance));

        var justBank = await BookAsync(owner, farm.Id, bank.Id);
        Assert.Equal(38800m, justBank.ClosingBalance);
        Assert.All(justBank.Lines, l => Assert.Equal(bank.Id, l.AccountId));
    }

    [Fact]
    public async Task Entries_are_checked_before_they_are_accepted()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var bank = await AccountAsync(owner, farm.Id, "City Bank", opening: 1000, openingDate: Today.AddDays(-5));

        Task<HttpResponseMessage> Post(AccountEntryRequest r) => owner.PostAsJsonAsync("/api/v1/cashbook/entries", r, Json);

        Assert.Equal(HttpStatusCode.BadRequest, (await Post(new(null, farm.Id, bank.Id, null, Today, AccountEntryKind.Transfer, 10, null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(new(null, farm.Id, bank.Id, bank.Id, Today, AccountEntryKind.Transfer, 10, null))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Post(new(null, farm.Id, bank.Id, null, Today.AddDays(-9), AccountEntryKind.OwnerIn, 10, null))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Post(new(null, farm.Id, Guid.NewGuid(), null, Today, AccountEntryKind.OwnerIn, 10, null))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Post(new(null, farm.Id, bank.Id, null, Today, AccountEntryKind.OwnerIn, 500, "Owner put in"))).StatusCode);
    }

    [Fact]
    public async Task An_account_with_money_in_it_cannot_be_closed_and_the_cash_box_never_can()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var bank = await AccountAsync(owner, farm.Id, "Bkash", MoneyAccountKind.MobileBanking, 700);
        var cash = (await BookAsync(owner, farm.Id)).Accounts.Single(a => a.IsDefault);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await owner.DeleteAsync($"/api/v1/cashbook/accounts/{bank.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await owner.DeleteAsync($"/api/v1/cashbook/accounts/{cash.Id}")).StatusCode);

        (await owner.PutAsJsonAsync($"/api/v1/cashbook/accounts/{bank.Id}", new UpdateAccountRequest("Bkash", 0, Today.AddDays(-20)), Json)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/v1/cashbook/accounts/{bank.Id}")).StatusCode);
        Assert.Single((await BookAsync(owner, farm.Id)).Accounts);
    }

    [Fact]
    public async Task Wages_appear_once_whether_or_not_they_were_booked_as_an_expense()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var worker = await ReadAsync<FarmOps.Application.Features.Wages.EmployeeDto>(
            await owner.PostAsJsonAsync("/api/v1/wages/employees", new FarmOps.Application.Features.Wages.EmployeeRequest(null, farm.Id, "Abdul", null, 500), Json));

        (await owner.PostAsJsonAsync("/api/v1/wages/payments", new FarmOps.Application.Features.Wages.WagePaymentRequest(null, worker.Id, Today, 3000, WagePaymentKind.Salary, null, true), Json)).EnsureSuccessStatusCode();
        (await owner.PostAsJsonAsync("/api/v1/wages/payments", new FarmOps.Application.Features.Wages.WagePaymentRequest(null, worker.Id, Today, 500, WagePaymentKind.Advance, null, false), Json)).EnsureSuccessStatusCode();

        var book = await BookAsync(owner, farm.Id);
        Assert.Equal(3500m, book.TotalOut);
        Assert.Equal(2, book.Lines.Count(l => l.MoneyOut > 0));
    }

    [Fact]
    public async Task One_business_cannot_use_or_see_anothers_accounts()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var bank = await AccountAsync(owner, farm.Id, "City Bank");
        var other = await OwnerAsync();
        var otherFarm = await CreateFarmAsync(other);

        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/v1/cashbook?farmId={farm.Id}")).StatusCode);
        var spend = await other.PostAsJsonAsync("/api/v1/expenses", Expense(otherFarm.Id, 100, Today, "Electricity") with { AccountId = bank.Id }, Json);
        Assert.True(spend.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.UnprocessableEntity or HttpStatusCode.BadRequest, spend.StatusCode.ToString());
    }
}
