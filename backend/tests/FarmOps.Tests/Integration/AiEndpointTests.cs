using System.Net;
using System.Net.Http.Json;
using FarmOps.Application.Common;
using FarmOps.Application.Features.Ai;
using FarmOps.Application.Features.Expenses;
using FarmOps.Domain.Enums;

namespace FarmOps.Tests.Integration;

public sealed class AiEndpointTests(ApiFactory factory) : ApiTestBase(factory)
{
    [Fact]
    public async Task Bangla_sentence_becomes_a_draft_and_nothing_is_saved()
    {
        var client = await OwnerAsync();
        var farm = await CreateFarmAsync(client);
        var pond = await CreateUnitAsync(client, farm.Id, "পুকুর ২");

        var response = await client.PostAsJsonAsync("/api/v1/ai/expense-draft",
            new ExpenseDraftRequest("আজ পুকুর ২ এর বেড়া মেরামতে ৪৫০০ টাকা দিলাম", "bn"), Json);
        response.EnsureSuccessStatusCode();
        var draft = await ReadAsync<ExpenseDraftDto>(response);

        Assert.Equal(4500m, draft.Amount);
        Assert.Equal("Repair", draft.Category);
        Assert.Equal(ExpenseScope.Unit, draft.Scope);
        Assert.Equal(pond.Id, draft.UnitId);
        Assert.Equal(farm.Id, draft.FarmId);
        Assert.Equal("heuristic", draft.Provider);

        Assert.Empty((await ReadAsync<PagedResult<ExpenseDto>>(await client.GetAsync("/api/v1/expenses"))).Items);
    }

    [Fact]
    public async Task English_sentence_with_a_month_becomes_a_period_draft()
    {
        var client = await OwnerAsync();
        await CreateFarmAsync(client);

        var draft = await ReadAsync<ExpenseDraftDto>(await client.PostAsJsonAsync("/api/v1/ai/expense-draft",
            new ExpenseDraftRequest("paid 12000 electricity bill for June", "en"), Json));

        Assert.Equal(12000m, draft.Amount);
        Assert.Equal("Electricity", draft.Category);
        Assert.Equal(ExpenseScope.Farm, draft.Scope);
        Assert.Equal(6, draft.CoverageStart.Month);
        Assert.Equal(1, draft.CoverageStart.Day);
        Assert.Equal(30, draft.CoverageEnd.Day);
    }

    [Fact]
    public async Task Gibberish_still_returns_a_draft_with_warnings()
    {
        var client = await OwnerAsync();
        await CreateFarmAsync(client);

        var draft = await ReadAsync<ExpenseDraftDto>(await client.PostAsJsonAsync("/api/v1/ai/expense-draft",
            new ExpenseDraftRequest("hello there", null), Json));

        Assert.Null(draft.Amount);
        Assert.Equal("Other", draft.Category);
        Assert.NotEmpty(draft.Warnings);
    }

    [Fact]
    public async Task Input_is_length_capped()
    {
        var client = await OwnerAsync();
        var response = await client.PostAsJsonAsync("/api/v1/ai/expense-draft", new ExpenseDraftRequest(new string('x', 501), null), Json);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
