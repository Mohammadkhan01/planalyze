using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using FarmOps.Application.Abstractions;
using FarmOps.Application.Features.Cycles;
using FarmOps.Application.Features.Notifications;
using FarmOps.Application.Features.Users;
using FarmOps.Domain.Enums;
using FarmOps.Infrastructure.Notifications;

namespace FarmOps.Tests.Integration;

public sealed class NotificationTests(ApiFactory factory) : ApiTestBase(factory)
{
    private static DateOnly Today => TestClock.Today;
    private static readonly Random Rng = new();

    private sealed class FakeSender : IMessageSender
    {
        public readonly List<(AlertChannel Channel, string To, string Text)> Sent = [];
        public bool Fail;
        public string Provider => "Fake";
        public bool IsReady => true;

        public Task<MessageResult> SendAsync(AlertChannel channel, string toPhone, string text, CancellationToken ct)
        {
            if (Fail) return Task.FromResult(MessageResult.Fail("Provider is down."));
            lock (Sent) Sent.Add((channel, toPhone, text));
            return Task.FromResult(MessageResult.Ok());
        }
    }

    private WebApplicationFactory<Program> WithSender(FakeSender sender, int digestHour = 0, int lastHour = 23) =>
        factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("Notifications:DigestHour", digestHour.ToString());
            b.UseSetting("Notifications:DigestLastHour", lastHour.ToString());
            b.ConfigureServices(s => s.AddScoped<IMessageSender>(_ => sender));
        });

    private static string NewPhone() => "+8801" + Rng.Next(100_000_000, 999_999_999);

    private static HttpClient Through(WebApplicationFactory<Program> app, HttpClient signedIn)
    {
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Authorization = signedIn.DefaultRequestHeaders.Authorization;
        return client;
    }

    private static Task<HttpResponseMessage> Save(HttpClient c, string? phone, AlertChannel channel, string language = "en") =>
        c.PutAsJsonAsync("/api/v1/notifications/settings", new NotificationSettingsRequest(phone, channel, language), Json);

    private static async Task<(Guid FarmId, Guid CycleId)> OverdueHerdAsync(HttpClient owner)
    {
        var farm = await CreateFarmAsync(owner, "Alert farm");
        var shed = await CreateUnitAsync(owner, farm.Id, "Shed", UnitType.Shed);
        var response = await owner.PostAsJsonAsync("/api/v1/cycles",
            new StartCycleRequest(shed.Id, EnterpriseType.Goat, "Late goats", Today.AddDays(-90), 10, Today.AddDays(-5)), Json);
        response.EnsureSuccessStatusCode();
        return (farm.Id, (await ReadAsync<CycleDto>(response)).Id);
    }

    [Fact]
    public async Task A_number_typed_the_local_way_is_saved_in_international_form()
    {
        var owner = await OwnerAsync();

        var saved = await ReadAsync<NotificationSettingsDto>(await Save(owner, "01712345678", AlertChannel.WhatsApp, "bn"));
        Assert.Equal("+8801712345678", saved.Phone);
        Assert.Equal(AlertChannel.WhatsApp, saved.Channel);
        Assert.Equal("bn", saved.Language);

        var again = await ReadAsync<NotificationSettingsDto>(await owner.GetAsync("/api/v1/notifications/settings"));
        Assert.Equal("+8801712345678", again.Phone);
    }

    [Fact]
    public async Task A_channel_needs_a_phone_and_a_bad_number_is_refused()
    {
        var owner = await OwnerAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await Save(owner, null, AlertChannel.Sms)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Save(owner, "12", AlertChannel.Sms)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Save(owner, "01712345678", AlertChannel.Sms, "fr")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Save(owner, null, AlertChannel.None)).StatusCode);
    }

    [Fact]
    public async Task A_test_message_says_so_plainly_when_no_provider_is_set_up()
    {
        var owner = await OwnerAsync();
        await Save(owner, "01712345678", AlertChannel.Sms);

        var settings = await ReadAsync<NotificationSettingsDto>(await owner.GetAsync("/api/v1/notifications/settings"));
        Assert.False(settings.ProviderReady);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await owner.PostAsync("/api/v1/notifications/test", null)).StatusCode);
    }

    [Fact]
    public async Task A_test_message_is_sent_to_the_saved_number_and_limited_to_five_a_day()
    {
        var fake = new FakeSender();
        using var app = WithSender(fake);
        var owner = await OwnerAsync();
        var phone = NewPhone();
        await Save(owner, phone, AlertChannel.WhatsApp);
        var client = Through(app, owner);

        for (var i = 0; i < 5; i++) (await client.PostAsync("/api/v1/notifications/test", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await client.PostAsync("/api/v1/notifications/test", null)).StatusCode);

        Assert.Equal(5, fake.Sent.Count(m => m.To == phone && m.Channel == AlertChannel.WhatsApp));
        var history = (await ReadAsync<NotificationSettingsDto>(await client.GetAsync("/api/v1/notifications/settings"))).Recent;
        Assert.All(history, h => Assert.Equal(NotificationStatus.Sent, h.Status));
    }

    [Fact]
    public async Task A_test_message_without_a_saved_number_is_refused()
    {
        var fake = new FakeSender();
        using var app = WithSender(fake);
        var owner = await OwnerAsync();

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Through(app, owner).PostAsync("/api/v1/notifications/test", null)).StatusCode);
        Assert.Empty(fake.Sent);
    }

    [Fact]
    public async Task The_daily_summary_is_sent_once_a_day_and_lists_what_needs_attention()
    {
        var fake = new FakeSender();
        using var app = WithSender(fake);
        var owner = await OwnerAsync();
        await OverdueHerdAsync(owner);
        var phone = NewPhone();
        await Save(owner, phone, AlertChannel.Sms);
        var runner = app.Services.GetRequiredService<AlertDigestRunner>();

        await runner.RunAsync(CancellationToken.None);
        var first = fake.Sent.Where(m => m.To == phone).ToList();
        Assert.Single(first);
        Assert.Equal(AlertChannel.Sms, first[0].Channel);
        Assert.Contains("Late goats", first[0].Text);

        await runner.RunAsync(CancellationToken.None);
        await runner.RunAsync(CancellationToken.None);
        Assert.Single(fake.Sent, m => m.To == phone);

        var history = (await ReadAsync<NotificationSettingsDto>(await Through(app, owner).GetAsync("/api/v1/notifications/settings"))).Recent;
        var digest = Assert.Single(history, h => h.Kind == "digest");
        Assert.Equal(NotificationStatus.Sent, digest.Status);
        Assert.True(digest.AlertCount >= 1);
    }

    [Fact]
    public async Task Someone_with_nothing_to_report_gets_no_message()
    {
        var fake = new FakeSender();
        using var app = WithSender(fake);
        var owner = await OwnerAsync();
        await CreateFarmAsync(owner);
        var phone = NewPhone();
        await Save(owner, phone, AlertChannel.Sms);

        await app.Services.GetRequiredService<AlertDigestRunner>().RunAsync(CancellationToken.None);

        Assert.DoesNotContain(fake.Sent, m => m.To == phone);
        var digest = Assert.Single((await ReadAsync<NotificationSettingsDto>(await Through(app, owner).GetAsync("/api/v1/notifications/settings"))).Recent);
        Assert.Equal(NotificationStatus.Skipped, digest.Status);
    }

    [Fact]
    public async Task A_failed_send_is_tried_again_later_and_then_not_repeated_once_it_goes_through()
    {
        var fake = new FakeSender { Fail = true };
        using var app = WithSender(fake);
        var owner = await OwnerAsync();
        await OverdueHerdAsync(owner);
        var phone = NewPhone();
        await Save(owner, phone, AlertChannel.Sms);
        var runner = app.Services.GetRequiredService<AlertDigestRunner>();

        var failed = await runner.RunAsync(CancellationToken.None);
        Assert.True(failed.Failed >= 1);
        var recent = (await ReadAsync<NotificationSettingsDto>(await Through(app, owner).GetAsync("/api/v1/notifications/settings"))).Recent;
        Assert.Equal(NotificationStatus.Failed, recent.Single(h => h.Kind == "digest").Status);
        Assert.Contains("Provider is down", recent.Single(h => h.Kind == "digest").Detail);

        fake.Fail = false;
        await runner.RunAsync(CancellationToken.None);
        await runner.RunAsync(CancellationToken.None);
        Assert.Single(fake.Sent, m => m.To == phone);
    }

    [Fact]
    public async Task A_send_that_keeps_failing_is_given_up_after_three_tries()
    {
        var fake = new FakeSender { Fail = true };
        using var app = WithSender(fake);
        var owner = await OwnerAsync();
        await OverdueHerdAsync(owner);
        await Save(owner, NewPhone(), AlertChannel.Sms);
        var runner = app.Services.GetRequiredService<AlertDigestRunner>();

        for (var i = 0; i < 3; i++) await runner.RunAsync(CancellationToken.None);
        fake.Fail = false;
        await runner.RunAsync(CancellationToken.None);

        var digest = (await ReadAsync<NotificationSettingsDto>(await Through(app, owner).GetAsync("/api/v1/notifications/settings"))).Recent.Single(h => h.Kind == "digest");
        Assert.Equal(NotificationStatus.Failed, digest.Status);
    }

    [Fact]
    public async Task Nothing_is_sent_outside_the_hours_set_for_summaries()
    {
        var fake = new FakeSender();
        using var app = WithSender(fake, digestHour: 24, lastHour: 24);
        var owner = await OwnerAsync();
        await OverdueHerdAsync(owner);
        var phone = NewPhone();
        await Save(owner, phone, AlertChannel.Sms);

        await app.Services.GetRequiredService<AlertDigestRunner>().RunAsync(CancellationToken.None);

        Assert.DoesNotContain(fake.Sent, m => m.To == phone);
    }

    [Fact]
    public async Task A_workers_summary_never_includes_money_the_owners_does()
    {
        var fake = new FakeSender();
        using var app = WithSender(fake);
        var owner = await OwnerAsync();
        var worker = await MemberAsync(owner, UserRole.Worker);
        var (farmId, _) = await OverdueHerdAsync(owner);
        var item = await ReadAsync<FarmOps.Application.Features.Stock.StockItemDto>(await owner.PostAsJsonAsync("/api/v1/stock/items",
            new FarmOps.Application.Features.Stock.StockItemRequest(null, farmId, "Medicine pack", StockCategory.Medicine, "box", 10), Json));
        await owner.PostAsJsonAsync("/api/v1/stock/movements",
            new FarmOps.Application.Features.Stock.CreateStockMovementRequest(null, item.Id, Today, StockMovementKind.In, 3, null, null, null, null, false), Json);
        await AddExpenseAsync(owner, Expense(farmId, 5000, Today.AddDays(-45), "Feed") with { Vendor = "Rahim Feeds", OnCredit = 5000 });

        var ownerPhone = NewPhone();
        var workerPhone = NewPhone();
        (await Save(owner, ownerPhone, AlertChannel.Sms)).EnsureSuccessStatusCode();
        (await Save(worker, workerPhone, AlertChannel.Sms)).EnsureSuccessStatusCode();

        await app.Services.GetRequiredService<AlertDigestRunner>().RunAsync(CancellationToken.None);

        Assert.Contains("Rahim Feeds", fake.Sent.Single(m => m.To == ownerPhone).Text);
        var forWorker = fake.Sent.Single(m => m.To == workerPhone).Text;
        Assert.DoesNotContain("Rahim Feeds", forWorker);
        Assert.Contains("Medicine pack", forWorker);
        Assert.DoesNotContain("Late goats", forWorker);
    }

    [Fact]
    public async Task The_owner_can_set_where_a_team_members_summary_goes_but_a_worker_cannot()
    {
        var owner = await OwnerAsync();
        var worker = await MemberAsync(owner, UserRole.Worker);
        var team = await ReadAsync<List<TeamMemberDto>>(await owner.GetAsync("/api/v1/users"));
        var member = team.Single(t => t.Role == UserRole.Worker);

        var set = await owner.PutAsJsonAsync($"/api/v1/users/{member.Id}/notifications", new NotificationSettingsRequest("01811111111", AlertChannel.Sms, "bn"), Json);
        Assert.Equal(HttpStatusCode.NoContent, set.StatusCode);

        var after = (await ReadAsync<List<TeamMemberDto>>(await owner.GetAsync("/api/v1/users"))).Single(t => t.Id == member.Id);
        Assert.Equal("+8801811111111", after.Phone);
        Assert.Equal(AlertChannel.Sms, after.AlertChannel);
        Assert.Equal("bn", after.AlertLanguage);

        Assert.Equal(HttpStatusCode.Forbidden,
            (await worker.PutAsJsonAsync($"/api/v1/users/{member.Id}/notifications", new NotificationSettingsRequest(null, AlertChannel.None, "en"), Json)).StatusCode);
    }

    [Fact]
    public async Task One_business_cannot_change_another_businesss_member()
    {
        var owner = await OwnerAsync();
        await MemberAsync(owner, UserRole.Worker);
        var member = (await ReadAsync<List<TeamMemberDto>>(await owner.GetAsync("/api/v1/users"))).Single(t => t.Role == UserRole.Worker);
        var other = await OwnerAsync();

        var response = await other.PutAsJsonAsync($"/api/v1/users/{member.Id}/notifications", new NotificationSettingsRequest("01811111111", AlertChannel.Sms, "en"), Json);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
