using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FarmOps.Application.Auth;
using FarmOps.Application.Features.Users;
using FarmOps.Domain.Enums;

namespace FarmOps.Tests.Integration;

/// <summary>Face and fingerprint sign-in: the device signs a one-time challenge and the server checks every part of the answer.</summary>
public sealed class PasskeyTests(ApiFactory factory) : ApiTestBase(factory)
{
    private const string Base = "/api/v1/auth/passkeys";

    private static async Task<(Guid Id, JsonElement Options)> OptionsAsync(HttpClient client, string path)
    {
        var response = await client.PostAsync($"{Base}/{path}", null);
        response.EnsureSuccessStatusCode();
        var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        return (doc.GetProperty("challengeId").GetGuid(), doc.GetProperty("options").Clone());
    }

    private async Task<HttpResponseMessage> EnrolAsync(HttpClient signedIn, TestAuthenticator device, string? label = "Chrome on Android")
    {
        var (id, options) = await OptionsAsync(signedIn, "register/options");
        return await signedIn.PostAsJsonAsync($"{Base}/register", new { challengeId = id, response = device.Register(options), label });
    }

    private async Task<HttpResponseMessage> SignInAsync(HttpClient anonymous, Func<JsonElement, object> answer, Guid? challengeId = null)
    {
        var (id, options) = await OptionsAsync(anonymous, "login/options");
        return await anonymous.PostAsJsonAsync($"{Base}/login", new { challengeId = challengeId ?? id, response = answer(options) });
    }

    private async Task<(HttpClient Owner, string WorkerEmail, Guid WorkerId, HttpClient Worker, TestAuthenticator Device)> EnrolledWorkerAsync()
    {
        var owner = await OwnerAsync();
        var email = $"worker-{Guid.NewGuid():N}@example.com";
        var created = await owner.PostAsJsonAsync("/api/v1/users", new CreateUserRequest(email, "Rahim Worker", Password, UserRole.Worker), Json);
        var member = await ReadAsync<TeamMemberDto>(created);
        var worker = await LoginAsync(email);
        var device = new TestAuthenticator();
        Assert.Equal(HttpStatusCode.Created, (await EnrolAsync(worker, device)).StatusCode);
        return (owner, email, member.Id, worker, device);
    }

    [Fact]
    public async Task Status_says_the_feature_is_on()
    {
        var status = await ReadAsync<PasskeyStatusDto>(await Anonymous().GetAsync($"{Base}/status"));
        Assert.True(status.Enabled);
    }

    [Fact]
    public async Task A_worker_sets_up_a_device_then_signs_in_from_the_login_screen_without_typing_anything()
    {
        var (_, email, _, _, device) = await EnrolledWorkerAsync();

        var anonymous = factory.CreateClient(new() { HandleCookies = false });
        var response = await SignInAsync(anonymous, o => device.Assert(o));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var auth = await ReadAsync<AuthResponse>(response);
        Assert.Equal(email, auth.User.Email);
        Assert.Equal(UserRole.Worker, auth.User.Role);
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith("farmops_refresh=") && c.Contains("httponly", StringComparison.OrdinalIgnoreCase));

        anonymous.DefaultRequestHeaders.Authorization = new("Bearer", auth.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync("/api/v1/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await anonymous.GetAsync("/api/v1/expenses")).StatusCode);
    }

    [Fact]
    public async Task Sign_in_records_when_each_device_was_last_used()
    {
        var (_, _, _, worker, device) = await EnrolledWorkerAsync();
        var before = await ReadAsync<List<PasskeyDto>>(await worker.GetAsync(Base));
        Assert.Single(before);
        Assert.Equal("Chrome on Android", before[0].Label);
        Assert.Null(before[0].LastUsedAtUtc);

        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(Anonymous(), o => device.Assert(o))).StatusCode);

        var after = await ReadAsync<List<PasskeyDto>>(await worker.GetAsync(Base));
        Assert.NotNull(after[0].LastUsedAtUtc);
    }

    [Fact]
    public async Task An_answer_cannot_be_replayed()
    {
        var (_, _, _, _, device) = await EnrolledWorkerAsync();
        var anonymous = Anonymous();
        var (id, options) = await OptionsAsync(anonymous, "login/options");
        var answer = device.Assert(options, signCount: 1);

        Assert.Equal(HttpStatusCode.OK, (await anonymous.PostAsJsonAsync($"{Base}/login", new { challengeId = id, response = answer })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync($"{Base}/login", new { challengeId = id, response = answer })).StatusCode);
    }

    [Fact]
    public async Task A_challenge_that_failed_is_still_used_up()
    {
        var (_, _, _, _, device) = await EnrolledWorkerAsync();
        var anonymous = Anonymous();
        var (id, options) = await OptionsAsync(anonymous, "login/options");

        var bad = device.Assert(options, signWith: TestAuthenticator.StrangerKey());
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync($"{Base}/login", new { challengeId = id, response = bad })).StatusCode);
        var good = device.Assert(options);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync($"{Base}/login", new { challengeId = id, response = good })).StatusCode);
    }

    [Fact]
    public async Task An_answer_from_another_website_is_refused()
    {
        var (_, _, _, _, device) = await EnrolledWorkerAsync();
        var response = await SignInAsync(Anonymous(), o => device.Assert(o, origin: "https://evil.example"));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task An_answer_signed_by_a_different_key_is_refused()
    {
        var (_, _, _, _, device) = await EnrolledWorkerAsync();
        var response = await SignInAsync(Anonymous(), o => device.Assert(o, signWith: TestAuthenticator.StrangerKey()));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task An_answer_without_a_face_or_fingerprint_check_is_refused()
    {
        var (_, _, _, _, device) = await EnrolledWorkerAsync();
        var response = await SignInAsync(Anonymous(), o => device.Assert(o, userVerified: false));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_device_nobody_set_up_is_refused()
    {
        var stranger = new TestAuthenticator();
        var response = await SignInAsync(Anonymous(), o => stranger.Assert(o));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task The_counter_must_move_forward()
    {
        var (_, _, _, _, device) = await EnrolledWorkerAsync();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(Anonymous(), o => device.Assert(o, signCount: 5))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignInAsync(Anonymous(), o => device.Assert(o, signCount: 3))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(Anonymous(), o => device.Assert(o, signCount: 6))).StatusCode);
    }

    [Fact]
    public async Task A_registration_challenge_cannot_be_used_to_sign_in()
    {
        var owner = await OwnerAsync();
        var (registerId, _) = await OptionsAsync(owner, "register/options");
        var device = new TestAuthenticator();
        var response = await SignInAsync(Anonymous(), o => device.Assert(o), registerId);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Another_person_cannot_finish_someone_elses_registration()
    {
        var alice = await OwnerAsync();
        var bob = await OwnerAsync();
        var (id, options) = await OptionsAsync(alice, "register/options");
        var device = new TestAuthenticator();
        var response = await bob.PostAsJsonAsync($"{Base}/register", new { challengeId = id, response = device.Register(options), label = "x" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(await ReadAsync<List<PasskeyDto>>(await bob.GetAsync(Base)));
    }

    [Fact]
    public async Task Setting_up_needs_a_signed_in_person_and_the_right_challenge()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Anonymous().PostAsync($"{Base}/register/options", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Anonymous().GetAsync(Base)).StatusCode);

        var owner = await OwnerAsync();
        var (id, options) = await OptionsAsync(owner, "register/options");
        var device = new TestAuthenticator();
        var wrong = await owner.PostAsJsonAsync($"{Base}/register", new { challengeId = id, response = device.Register(options, challengeOverride: TestAuthenticator.B64([1, 2, 3])), label = "x" });
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
    }

    [Fact]
    public async Task A_person_can_remove_their_own_device_and_then_it_no_longer_signs_in()
    {
        var (_, _, _, worker, device) = await EnrolledWorkerAsync();
        var list = await ReadAsync<List<PasskeyDto>>(await worker.GetAsync(Base));

        Assert.Equal(HttpStatusCode.NoContent, (await worker.DeleteAsync($"{Base}/{list[0].Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignInAsync(Anonymous(), o => device.Assert(o))).StatusCode);
    }

    [Fact]
    public async Task Nobody_can_remove_another_persons_device()
    {
        var (_, _, _, worker, _) = await EnrolledWorkerAsync();
        var other = await OwnerAsync();
        var list = await ReadAsync<List<PasskeyDto>>(await worker.GetAsync(Base));

        Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync($"{Base}/{list[0].Id}")).StatusCode);
        Assert.Single(await ReadAsync<List<PasskeyDto>>(await worker.GetAsync(Base)));
    }

    [Fact]
    public async Task The_owner_can_cut_off_a_workers_devices_after_a_lost_phone()
    {
        var (owner, _, workerId, worker, device) = await EnrolledWorkerAsync();

        var team = await ReadAsync<List<TeamMemberDto>>(await owner.GetAsync("/api/v1/users"));
        Assert.Equal(1, team.Single(t => t.Id == workerId).PasskeyCount);

        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/v1/users/{workerId}/passkeys")).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await SignInAsync(Anonymous(), o => device.Assert(o))).StatusCode);
        Assert.Empty(await ReadAsync<List<PasskeyDto>>(await worker.GetAsync(Base)));
        team = await ReadAsync<List<TeamMemberDto>>(await owner.GetAsync("/api/v1/users"));
        Assert.Equal(0, team.Single(t => t.Id == workerId).PasskeyCount);
    }

    [Fact]
    public async Task Resetting_a_workers_password_also_cuts_off_their_devices()
    {
        var (owner, _, workerId, _, device) = await EnrolledWorkerAsync();

        var reset = await owner.PostAsJsonAsync($"/api/v1/users/{workerId}/reset-password", new ResetPasswordRequest("Temp-pass-456"), Json);
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await SignInAsync(Anonymous(), o => device.Assert(o))).StatusCode);
    }

    [Fact]
    public async Task Only_the_owner_of_the_business_can_cut_off_its_workers_devices()
    {
        var (_, _, workerId, worker, _) = await EnrolledWorkerAsync();
        var otherOwner = await OwnerAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await worker.DeleteAsync($"/api/v1/users/{workerId}/passkeys")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherOwner.DeleteAsync($"/api/v1/users/{workerId}/passkeys")).StatusCode);
    }

    [Fact]
    public async Task A_person_can_have_a_limited_number_of_devices()
    {
        var worker = (await EnrolledWorkerAsync()).Worker;
        for (var i = 0; i < 4; i++) Assert.Equal(HttpStatusCode.Created, (await EnrolAsync(worker, new TestAuthenticator())).StatusCode);

        var sixth = await worker.PostAsync($"{Base}/register/options", null);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, sixth.StatusCode);
    }
}
