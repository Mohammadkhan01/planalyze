using System.Net;
using System.Net.Http.Json;
using FarmOps.Application.Features.Animals;
using FarmOps.Application.Features.Buyers;
using FarmOps.Application.Features.Livestock;
using FarmOps.Domain.Enums;

namespace FarmOps.Tests.Integration;

public sealed class AnimalTests(ApiFactory factory) : ApiTestBase(factory)
{
    private static DateOnly Today => TestClock.Today;

    private static AnimalRequest Cow(Guid farmId, string tag, AnimalSex sex = AnimalSex.Female, AnimalPurpose purpose = AnimalPurpose.Dairy,
        Guid? sire = null, Guid? dam = null, Guid? cycle = null, decimal? purchase = null, decimal? target = null, EnterpriseType species = EnterpriseType.Cattle) =>
        new(null, farmId, species, tag, null, sex, "Sahiwal", Today.AddYears(-3), purpose, sire, dam, null, null, null, purchase, target, cycle, null);

    private static async Task<AnimalListItemDto> AddAsync(HttpClient c, AnimalRequest r)
    {
        var response = await c.PostAsJsonAsync("/api/v1/animals", r, Json);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return await ReadAsync<AnimalListItemDto>(response);
    }

    private static Task<HttpResponseMessage> Weigh(HttpClient c, Guid animalId, decimal kg, int daysAgo, Guid? id = null) =>
        c.PostAsJsonAsync($"/api/v1/animals/{animalId}/weights", new WeightRequest(id, Today.AddDays(-daysAgo), kg, null), Json);

    private static async Task<AnimalDetailDto> DetailAsync(HttpClient c, Guid id) =>
        await ReadAsync<AnimalDetailDto>(await c.GetAsync($"/api/v1/animals/{id}"));

    private static async Task<(Guid FarmId, Guid CycleId)> HerdAsync(HttpClient owner, int head = 10)
    {
        var farm = await CreateFarmAsync(owner);
        var shed = await CreateUnitAsync(owner, farm.Id, "Cattle shed", UnitType.Shed);
        var cycle = await StartCycleAsync(owner, shed.Id, EnterpriseType.Cattle, "Cattle herd", Today.AddDays(-60), head);
        return (farm.Id, cycle.Id);
    }

    [Fact]
    public async Task An_animal_is_added_with_its_breed_and_listed_and_a_tag_cannot_be_used_twice_on_a_farm()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var cow = await AddAsync(owner, Cow(farm.Id, "C-01"));

        Assert.Equal("Sahiwal", cow.Breed);
        Assert.Equal(36, cow.AgeMonths);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync("/api/v1/animals", Cow(farm.Id, "c-01"), Json)).StatusCode);

        var other = await CreateFarmAsync(owner, "Second farm");
        Assert.Equal(HttpStatusCode.Created, (await owner.PostAsJsonAsync("/api/v1/animals", Cow(other.Id, "C-01"), Json)).StatusCode);

        var list = await ReadAsync<List<AnimalListItemDto>>(await owner.GetAsync($"/api/v1/animals?farmId={farm.Id}"));
        Assert.Single(list);
    }

    [Fact]
    public async Task Parents_must_be_the_right_sex_and_show_on_the_calf()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var bull = await AddAsync(owner, Cow(farm.Id, "B-01", AnimalSex.Male, AnimalPurpose.Breeding));
        var cow = await AddAsync(owner, Cow(farm.Id, "C-01"));

        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync("/api/v1/animals", Cow(farm.Id, "X-1", sire: cow.Id), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync("/api/v1/animals", Cow(farm.Id, "X-2", dam: bull.Id), Json)).StatusCode);

        var calf = await AddAsync(owner, Cow(farm.Id, "C-02", sire: bull.Id, dam: cow.Id));
        Assert.Equal("B-01", calf.Sire);
        Assert.Equal("C-01", calf.Dam);
        Assert.Equal("C-02", (await DetailAsync(owner, cow.Id)).Offspring.Single().Tag);
    }

    [Fact]
    public async Task Weighings_give_a_daily_gain_and_the_latest_weight()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var steer = await AddAsync(owner, Cow(farm.Id, "S-01", AnimalSex.Male, AnimalPurpose.Fattening));

        Assert.Null((await DetailAsync(owner, steer.Id)).Summary.DailyGainKg);
        (await Weigh(owner, steer.Id, 100, 20)).EnsureSuccessStatusCode();
        Assert.Null((await DetailAsync(owner, steer.Id)).Summary.DailyGainKg);
        (await Weigh(owner, steer.Id, 110, 0)).EnsureSuccessStatusCode();

        var summary = (await DetailAsync(owner, steer.Id)).Summary;
        Assert.Equal(110m, summary.LatestKg);
        Assert.Equal(0.5m, summary.DailyGainKg);
    }

    [Fact]
    public async Task A_weighing_sent_twice_with_the_same_id_is_saved_once_and_odd_dates_are_refused()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var steer = await AddAsync(owner, Cow(farm.Id, "S-01", AnimalSex.Male, AnimalPurpose.Fattening));
        var id = Guid.NewGuid();

        (await Weigh(owner, steer.Id, 200, 1, id)).EnsureSuccessStatusCode();
        (await Weigh(owner, steer.Id, 200, 1, id)).EnsureSuccessStatusCode();
        Assert.Single((await DetailAsync(owner, steer.Id)).Weights);

        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync($"/api/v1/animals/{steer.Id}/weights", new WeightRequest(null, Today.AddDays(2), 210, null), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Weigh(owner, steer.Id, 210, 500)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Weigh(owner, steer.Id, 0, 1)).StatusCode);
    }

    [Fact]
    public async Task The_Eid_plan_projects_each_animal_to_the_sale_day_and_prices_it()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var steer = await AddAsync(owner, Cow(farm.Id, "S-01", AnimalSex.Male, AnimalPurpose.Fattening, purchase: 50000));
        var priced = await AddAsync(owner, Cow(farm.Id, "S-02", AnimalSex.Male, AnimalPurpose.Fattening, purchase: 40000, target: 90000));
        var unweighed = await AddAsync(owner, Cow(farm.Id, "S-03", AnimalSex.Male, AnimalPurpose.Fattening));
        foreach (var a in new[] { steer, priced })
        {
            await Weigh(owner, a.Id, 200, 20);
            await Weigh(owner, a.Id, 210, 0);
        }

        var plan = await ReadAsync<EidPlanDto>(await owner.GetAsync($"/api/v1/animals/eid-plan?farmId={farm.Id}&targetDate={Today.AddDays(30):yyyy-MM-dd}&pricePerKg=600"));

        Assert.Equal(3, plan.Animals);
        Assert.Equal(2, plan.Counted);
        Assert.Equal(1, plan.NeedWeighing);

        var a1 = plan.Rows.Single(r => r.Tag == "S-01");
        Assert.Equal(225m, a1.ProjectedKg);
        Assert.Equal(135000m, a1.ExpectedPrice);
        Assert.Equal(0.5m, a1.DailyGainKg);
        Assert.False(a1.GainAssumed);

        var a2 = plan.Rows.Single(r => r.Tag == "S-02");
        Assert.Equal(90000m, a2.ExpectedPrice);

        Assert.Equal("no-weight", plan.Rows.Single(r => r.Tag == "S-03").Flag);
        Assert.Equal(135000m + 90000m, plan.ExpectedTotal);
    }

    [Fact]
    public async Task The_Eid_plan_can_assume_a_gain_for_animals_with_one_weighing()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var steer = await AddAsync(owner, Cow(farm.Id, "S-01", AnimalSex.Male, AnimalPurpose.Fattening));
        await Weigh(owner, steer.Id, 200, 0);

        var plain = await ReadAsync<EidPlanDto>(await owner.GetAsync($"/api/v1/animals/eid-plan?farmId={farm.Id}&targetDate={Today.AddDays(20):yyyy-MM-dd}&pricePerKg=500"));
        Assert.Equal("needs-gain", plain.Rows.Single().Flag);

        var assumed = await ReadAsync<EidPlanDto>(await owner.GetAsync($"/api/v1/animals/eid-plan?farmId={farm.Id}&targetDate={Today.AddDays(20):yyyy-MM-dd}&pricePerKg=500&dailyGainKg=0.6"));
        var row = assumed.Rows.Single();
        Assert.True(row.GainAssumed);
        Assert.Equal(212m, row.ProjectedKg);
        Assert.Equal(106000m, row.ExpectedPrice);
    }

    [Fact]
    public async Task Workers_can_weigh_and_record_milk_but_never_see_or_enter_prices_or_the_sale_plan()
    {
        var owner = await OwnerAsync();
        var worker = await MemberAsync(owner, UserRole.Worker);
        var farm = await CreateFarmAsync(owner);
        var cow = await AddAsync(owner, Cow(farm.Id, "C-01", purchase: 80000, target: 120000));

        Assert.Equal(HttpStatusCode.Created, (await Weigh(worker, cow.Id, 300, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await worker.PostAsJsonAsync("/api/v1/animals", Cow(farm.Id, "C-09", purchase: 5000), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await worker.PostAsJsonAsync("/api/v1/animals", Cow(farm.Id, "C-08"), Json)).StatusCode);

        var seen = await DetailAsync(worker, cow.Id);
        Assert.Null(seen.PurchasePrice);
        Assert.Null(seen.TargetPrice);
        Assert.False(seen.CanEdit);

        Assert.Equal(HttpStatusCode.Forbidden, (await worker.GetAsync($"/api/v1/animals/eid-plan?farmId={farm.Id}&targetDate={Today.AddDays(5):yyyy-MM-dd}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await worker.PutAsJsonAsync($"/api/v1/animals/{cow.Id}", Cow(farm.Id, "C-01"), Json)).StatusCode);
    }

    [Fact]
    public async Task Milk_is_saved_per_cow_per_session_and_a_second_entry_replaces_the_first()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var cow = await AddAsync(owner, Cow(farm.Id, "C-01"));
        var cow2 = await AddAsync(owner, Cow(farm.Id, "C-02"));

        (await owner.PostAsJsonAsync($"/api/v1/animals/{cow.Id}/milk", new MilkRequest(null, Today, MilkSession.Morning, 5), Json)).EnsureSuccessStatusCode();
        (await owner.PostAsJsonAsync($"/api/v1/animals/{cow.Id}/milk", new MilkRequest(null, Today, MilkSession.Morning, 6.5m), Json)).EnsureSuccessStatusCode();
        (await owner.PostAsJsonAsync($"/api/v1/animals/{cow.Id}/milk", new MilkRequest(null, Today, MilkSession.Evening, 4), Json)).EnsureSuccessStatusCode();

        var day = (await DetailAsync(owner, cow.Id)).Milk.Single();
        Assert.Equal(6.5m, day.Morning);
        Assert.Equal(4m, day.Evening);
        Assert.Equal(10.5m, day.Total);

        var batch = await owner.PostAsJsonAsync("/api/v1/animals/milk-batch",
            new MilkBatchRequest(farm.Id, Today, MilkSession.Evening, [new MilkBatchItem(cow.Id, 5), new MilkBatchItem(cow2.Id, 3.5m)]), Json);
        batch.EnsureSuccessStatusCode();
        Assert.Equal(2, await ReadAsync<int>(batch));

        var sheet = await ReadAsync<List<MilkSheetRowDto>>(await owner.GetAsync($"/api/v1/animals/milk-sheet?farmId={farm.Id}&date={Today:yyyy-MM-dd}"));
        Assert.Equal(5m, sheet.Single(r => r.Tag == "C-01").Evening);
        Assert.Equal(3.5m, sheet.Single(r => r.Tag == "C-02").Evening);
        Assert.Null(sheet.Single(r => r.Tag == "C-02").Morning);
    }

    [Fact]
    public async Task Milk_cannot_be_recorded_for_a_bull_or_with_a_repeated_cow()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var bull = await AddAsync(owner, Cow(farm.Id, "B-01", AnimalSex.Male, AnimalPurpose.Breeding));
        var cow = await AddAsync(owner, Cow(farm.Id, "C-01"));

        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await owner.PostAsJsonAsync($"/api/v1/animals/{bull.Id}/milk", new MilkRequest(null, Today, MilkSession.Morning, 5), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await owner.PostAsJsonAsync("/api/v1/animals/milk-batch", new MilkBatchRequest(farm.Id, Today, MilkSession.Morning, [new MilkBatchItem(cow.Id, 2), new MilkBatchItem(cow.Id, 3)]), Json)).StatusCode);
    }

    [Fact]
    public async Task Breeding_sets_the_expected_calving_date_and_a_calving_adds_the_calves_to_the_herd()
    {
        var owner = await OwnerAsync();
        var (farmId, cycleId) = await HerdAsync(owner, 10);
        var cow = await AddAsync(owner, Cow(farmId, "C-01", cycle: cycleId));

        var served = Today.AddDays(-270);
        (await owner.PostAsJsonAsync($"/api/v1/animals/{cow.Id}/events",
            new AnimalEventRequest(null, served, AnimalEventKind.Breeding, "Bull B-77", "AI", null, null, null), Json)).EnsureSuccessStatusCode();
        var summary = (await DetailAsync(owner, cow.Id)).Summary;
        Assert.Equal(served.AddDays(283), summary.ExpectedCalving);

        var calving = await owner.PostAsJsonAsync($"/api/v1/animals/{cow.Id}/events",
            new AnimalEventRequest(null, Today, AnimalEventKind.Calving, null, null, null, 2, [new CalfRequest(null, "C-02", AnimalSex.Female, 25), new CalfRequest(null, "C-03", AnimalSex.Male, 28)]), Json);
        Assert.Equal(HttpStatusCode.Created, calving.StatusCode);

        var detail = await DetailAsync(owner, cow.Id);
        Assert.Equal(2, detail.Offspring.Count);
        Assert.Null(detail.Summary.ExpectedCalving);
        Assert.Equal(12, (await ReadAsync<List<LivestockSummaryDto>>(await owner.GetAsync($"/api/v1/livestock/summary?farmId={farmId}"))).Single().Current);

        var calf = (await ReadAsync<List<AnimalListItemDto>>(await owner.GetAsync($"/api/v1/animals?farmId={farmId}"))).Single(a => a.Tag == "C-03");
        Assert.Equal(28m, calf.LatestKg);
        Assert.Equal("C-01", calf.Dam);
    }

    [Fact]
    public async Task A_calving_with_a_clashing_tag_saves_nothing()
    {
        var owner = await OwnerAsync();
        var (farmId, cycleId) = await HerdAsync(owner, 10);
        var cow = await AddAsync(owner, Cow(farmId, "C-01", cycle: cycleId));
        await AddAsync(owner, Cow(farmId, "C-02"));

        var calving = await owner.PostAsJsonAsync($"/api/v1/animals/{cow.Id}/events",
            new AnimalEventRequest(null, Today, AnimalEventKind.Calving, null, null, null, 2, [new CalfRequest(null, "C-03", AnimalSex.Female, null), new CalfRequest(null, "C-02", AnimalSex.Male, null)]), Json);

        Assert.Equal(HttpStatusCode.Conflict, calving.StatusCode);
        Assert.Equal(2, (await ReadAsync<List<AnimalListItemDto>>(await owner.GetAsync($"/api/v1/animals?farmId={farmId}"))).Count);
        Assert.Equal(10, (await ReadAsync<List<LivestockSummaryDto>>(await owner.GetAsync($"/api/v1/livestock/summary?farmId={farmId}"))).Single().Current);
    }

    [Fact]
    public async Task Selling_an_animal_records_the_sale_the_buyer_owes_for_and_reduces_the_herd()
    {
        var owner = await OwnerAsync();
        var (farmId, cycleId) = await HerdAsync(owner, 10);
        var steer = await AddAsync(owner, Cow(farmId, "S-01", AnimalSex.Male, AnimalPurpose.Fattening, cycle: cycleId));
        var id = Guid.NewGuid();

        var sold = new AnimalExitRequest(id, AnimalStatus.Sold, Today, "Karim Bepary", 120000, 100000);
        (await owner.PostAsJsonAsync($"/api/v1/animals/{steer.Id}/exit", sold, Json)).EnsureSuccessStatusCode();
        (await owner.PostAsJsonAsync($"/api/v1/animals/{steer.Id}/exit", sold, Json)).EnsureSuccessStatusCode();

        var after = await DetailAsync(owner, steer.Id);
        Assert.Equal(AnimalStatus.Sold, after.Summary.Status);
        Assert.Equal(120000m, after.ExitPrice);
        Assert.Equal(9, (await ReadAsync<List<LivestockSummaryDto>>(await owner.GetAsync($"/api/v1/livestock/summary?farmId={farmId}"))).Single().Current);
        Assert.Equal(20000m, (await ReadAsync<List<BuyerBalanceDto>>(await owner.GetAsync($"/api/v1/buyers?farmId={farmId}"))).Single().Due);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Weigh(owner, steer.Id, 300, 0)).StatusCode);
        Assert.Empty(await ReadAsync<List<AnimalListItemDto>>(await owner.GetAsync($"/api/v1/animals?farmId={farmId}&status=Active")));
    }

    [Fact]
    public async Task A_death_counts_against_the_batch_and_a_tag_can_be_reused_afterwards()
    {
        var owner = await OwnerAsync();
        var (farmId, cycleId) = await HerdAsync(owner, 10);
        var cow = await AddAsync(owner, Cow(farmId, "C-01", cycle: cycleId));

        (await owner.PostAsJsonAsync($"/api/v1/animals/{cow.Id}/exit", new AnimalExitRequest(null, AnimalStatus.Dead, Today, null, null, null), Json)).EnsureSuccessStatusCode();

        var summary = (await ReadAsync<List<LivestockSummaryDto>>(await owner.GetAsync($"/api/v1/livestock/summary?farmId={farmId}"))).Single();
        Assert.Equal(1, summary.Deaths);
        Assert.Equal(9, summary.Current);
        Assert.Equal(HttpStatusCode.Created, (await owner.PostAsJsonAsync("/api/v1/animals", Cow(farmId, "C-01"), Json)).StatusCode);
    }

    [Fact]
    public async Task A_sale_price_cannot_be_given_with_a_death()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var cow = await AddAsync(owner, Cow(farm.Id, "C-01"));

        var response = await owner.PostAsJsonAsync($"/api/v1/animals/{cow.Id}/exit", new AnimalExitRequest(null, AnimalStatus.Dead, Today, "X", 1000, null), Json);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task One_business_cannot_see_or_change_another_businesss_animals()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var cow = await AddAsync(owner, Cow(farm.Id, "C-01"));
        var other = await OwnerAsync();
        var otherFarm = await CreateFarmAsync(other);

        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/v1/animals/{cow.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Weigh(other, cow.Id, 100, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/v1/animals?farmId={farm.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await other.PostAsJsonAsync("/api/v1/animals", Cow(otherFarm.Id, "C-02", sire: cow.Id), Json)).StatusCode);
    }

    [Fact]
    public async Task Alerts_warn_about_cows_due_to_calve_and_fattening_animals_not_weighed_for_a_month()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var soon = await AddAsync(owner, Cow(farm.Id, "C-01"));
        var imminent = await AddAsync(owner, Cow(farm.Id, "C-02"));
        var far = await AddAsync(owner, Cow(farm.Id, "C-03"));
        var steer = await AddAsync(owner, Cow(farm.Id, "S-01", AnimalSex.Male, AnimalPurpose.Fattening));
        await Weigh(owner, steer.Id, 250, 40);

        async Task Serve(AnimalListItemDto cow, int daysAgo) =>
            (await owner.PostAsJsonAsync($"/api/v1/animals/{cow.Id}/events", new AnimalEventRequest(null, Today.AddDays(-daysAgo), AnimalEventKind.Breeding, null, "AI", null, null, null), Json)).EnsureSuccessStatusCode();
        await Serve(soon, 275);
        await Serve(imminent, 281);
        await Serve(far, 100);

        var alerts = await ReadAsync<List<FarmOps.Application.Features.Alerts.AlertDto>>(await owner.GetAsync($"/api/v1/alerts?farmId={farm.Id}"));
        var calving = alerts.Where(a => a.Kind == "calving-soon").ToList();
        Assert.Equal(2, calving.Count);
        Assert.Equal("critical", calving.Single(a => a.Subject == "C-02").Severity);
        Assert.Equal("warning", calving.Single(a => a.Subject == "C-01").Severity);
        Assert.Equal(1m, alerts.Single(a => a.Kind == "weigh-due").Amount);

        var worker = await MemberAsync(owner, UserRole.Worker);
        var seen = await ReadAsync<List<FarmOps.Application.Features.Alerts.AlertDto>>(await worker.GetAsync($"/api/v1/alerts?farmId={farm.Id}"));
        Assert.Contains(seen, a => a.Kind == "calving-soon");
    }
}
