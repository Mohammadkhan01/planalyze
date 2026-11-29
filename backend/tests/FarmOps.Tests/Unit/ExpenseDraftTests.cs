using FarmOps.Application.Abstractions;
using FarmOps.Application.Features.Ai;
using FarmOps.Domain.Enums;
using FarmOps.Infrastructure.Ai;
using Microsoft.Extensions.Logging.Abstractions;

namespace FarmOps.Tests.Unit;

public sealed class ExpenseDraftTests
{
    private static readonly DateOnly Today = new(2026, 11, 29);
    private static readonly ContextFarm Farm = new(Guid.NewGuid(), "Green Valley");
    private static readonly ContextUnit Pond2 = new(Guid.NewGuid(), Farm.Id, "পুকুর ২", UnitType.Pond);
    private static readonly ContextUnit Pond1 = new(Guid.NewGuid(), Farm.Id, "Pond 1", UnitType.Pond);
    private static readonly ContextUnit Pond10 = new(Guid.NewGuid(), Farm.Id, "Pond 10", UnitType.Pond);
    private static readonly ContextCycle FishCycle = new(Guid.NewGuid(), Farm.Id, Pond1.Id, "Rui batch", EnterpriseType.Fish);

    private static readonly ExpenseExtractionContext Context = new(
        Today, [Farm], [Pond2, Pond1, Pond10], [FishCycle],
        ["Feed", "Electricity", "Repair", "Labor", "Fuel", "Equipment", "Other"]);

    private static async Task<ExpenseDraftDto> DraftAsync(string text)
    {
        var raw = await new HeuristicExpenseExtractor().ExtractAsync(text, Context, default);
        return ExpenseDraftValidator.Validate(raw, Context, 1_000_000m);
    }

    [Fact]
    public async Task Bangla_repair_sentence_with_bangla_digits_and_a_unit_name_containing_a_digit()
    {
        var draft = await DraftAsync("আজ পুকুর ২ এর বেড়া মেরামতে ৪৫০০ টাকা দিলাম");

        Assert.Equal(4500m, draft.Amount);
        Assert.Equal("Repair", draft.Category);
        Assert.Equal(ExpenseScope.Unit, draft.Scope);
        Assert.Equal(Pond2.Id, draft.UnitId);
        Assert.Equal(Today, draft.ExpenseDate);
        Assert.Equal(0.9, draft.Confidence["amount"]);
    }

    [Fact]
    public async Task English_month_sentence_becomes_a_farm_wide_period()
    {
        var draft = await DraftAsync("paid 12,000 electricity bill for June");

        Assert.Equal(12000m, draft.Amount);
        Assert.Equal("Electricity", draft.Category);
        Assert.Equal(ExpenseScope.Farm, draft.Scope);
        Assert.Equal(new DateOnly(2026, 6, 1), draft.CoverageStart);
        Assert.Equal(new DateOnly(2026, 6, 30), draft.CoverageEnd);
        Assert.Equal(new DateOnly(2026, 6, 30), draft.ExpenseDate);
        Assert.Equal(Farm.Id, draft.FarmId);
    }

    [Fact]
    public async Task A_later_month_than_today_means_last_year()
    {
        var draft = await DraftAsync("tk 5000 diesel for december");
        Assert.Equal(new DateOnly(2025, 12, 1), draft.CoverageStart);
        Assert.Equal("Fuel", draft.Category);
    }

    [Fact]
    public async Task Unit_names_match_on_word_boundaries_and_prefer_the_longest_name()
    {
        var one = await DraftAsync("bought feed 3000 tk for Pond 1");
        Assert.Equal(Pond1.Id, one.UnitId);

        var ten = await DraftAsync("bought feed 3000 tk for Pond 10");
        Assert.Equal(Pond10.Id, ten.UnitId);
    }

    [Fact]
    public async Task Cycle_name_gives_cycle_scope()
    {
        var draft = await DraftAsync("feed for Rui batch 8000 taka");
        Assert.Equal(ExpenseScope.Cycle, draft.Scope);
        Assert.Equal(FishCycle.Id, draft.CycleId);
        Assert.Equal(8000m, draft.Amount);
    }

    [Fact]
    public async Task Enterprise_keywords_give_enterprise_scope()
    {
        var draft = await DraftAsync("মুরগির খাবার ১২০০০ টাকা");
        Assert.Equal(ExpenseScope.Enterprise, draft.Scope);
        Assert.Equal(EnterpriseType.Poultry, draft.Enterprise);
        Assert.Equal("Feed", draft.Category);
    }

    [Fact]
    public async Task Amount_without_a_currency_marker_ignores_years_and_is_low_confidence()
    {
        var draft = await DraftAsync("labour 2500 paid june 2026");
        Assert.Equal(2500m, draft.Amount);
        Assert.Equal(0.5, draft.Confidence["amount"]);
        Assert.Equal(2026, draft.CoverageStart.Year);
    }

    [Fact]
    public async Task Buying_equipment_is_marked_capital()
    {
        var draft = await DraftAsync("bought a new water pump 22000 tk");
        Assert.Equal("Equipment", draft.Category);
        Assert.Equal(ExpenseNature.Capital, draft.Nature);
        Assert.Contains(draft.Warnings, w => w.Contains("Capital"));
    }

    [Fact]
    public async Task Yesterday_and_vendor_are_understood()
    {
        var draft = await DraftAsync("yesterday paid 800 tk for fuel from Rahim Traders");
        Assert.Equal(Today.AddDays(-1), draft.ExpenseDate);
        Assert.Equal("Rahim Traders", draft.Vendor);
    }

    [Fact]
    public async Task Unclear_text_yields_warnings_not_a_failure()
    {
        var draft = await DraftAsync("hello there");
        Assert.Null(draft.Amount);
        Assert.Equal("Other", draft.Category);
        Assert.Contains(draft.Warnings, w => w.Contains("amount"));
    }

    [Fact]
    public void Validator_treats_model_output_as_untrusted()
    {
        var foreignUnit = Guid.NewGuid();
        var raw = new RawExpenseDraft(
            Amount: 99_999_999.456m, Category: "'; DROP TABLE Expenses;--", Scope: ExpenseScope.Unit, Enterprise: null,
            FarmId: Guid.NewGuid(), UnitId: foreignUnit, CycleId: null,
            Date: Today.AddYears(1), CoverageStart: Today, CoverageEnd: Today.AddDays(-3),
            Nature: ExpenseNature.Operating, Vendor: new string('v', 500), Note: null,
            Confidence: new Dictionary<string, double> { ["amount"] = 7, ["category"] = double.NaN }, Provider: "test");

        var draft = ExpenseDraftValidator.Validate(raw, Context, 1_000_000m);

        Assert.Equal(99_999_999.46m, draft.Amount);
        Assert.Contains(draft.Warnings, w => w.Contains("unusually large"));
        Assert.Equal("Other", draft.Category);
        Assert.Equal(ExpenseScope.Farm, draft.Scope);
        Assert.Null(draft.UnitId);
        Assert.Equal(Farm.Id, draft.FarmId);
        Assert.Equal(Today, draft.ExpenseDate);
        Assert.Equal(draft.ExpenseDate, draft.CoverageStart);
        Assert.Equal(120, draft.Vendor!.Length);
        Assert.Equal(1.0, draft.Confidence["amount"]);
        Assert.Equal(0.0, draft.Confidence["category"]);
    }

    [Fact]
    public async Task Resilient_extractor_falls_back_when_the_provider_fails()
    {
        var failing = new Failing();
        var sut = new ResilientExpenseExtractor(failing, new HeuristicExpenseExtractor(), NullLogger<ResilientExpenseExtractor>.Instance);

        var raw = await sut.ExtractAsync("paid 500 for fuel", Context, default);

        Assert.Equal("heuristic", raw.Provider);
        Assert.Equal(500m, raw.Amount);
    }

    private sealed class Failing : IExpenseExtractor
    {
        public string Name => "failing";
        public Task<RawExpenseDraft> ExtractAsync(string text, ExpenseExtractionContext context, CancellationToken ct) =>
            throw new HttpRequestException("boom");
    }
}
