using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FarmOps.Application.Auth;
using FarmOps.Application.Features.Users;
using FarmOps.Domain.Enums;

namespace FarmOps.Tests.Integration;

public sealed class SessionSecurityTests(ApiFactory factory) : ApiTestBase(factory)
{
    private HttpClient NoCookies() =>
        factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { HandleCookies = false });

    private static string? RefreshCookieOf(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.FirstOrDefault(v => v.StartsWith("farmops_refresh=", StringComparison.Ordinal))
            : null;

    private static string CookieValue(string setCookie) => setCookie.Split(';')[0]["farmops_refresh=".Length..];

    private static HttpRequestMessage Post(string url, string? cookie = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url);
        if (cookie is not null) request.Headers.Add("Cookie", $"farmops_refresh={cookie}");
        return request;
    }

    private async Task<(string Email, string Cookie)> RegisterAsync()
    {
        var email = $"s-{Guid.NewGuid():N}@example.com";
        var response = await Anonymous().PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(email, "Sam", Password, "Sam Farms"), Json);
        response.EnsureSuccessStatusCode();
        return (email, CookieValue(RefreshCookieOf(response)!));
    }

    [Fact]
    public async Task The_refresh_token_is_an_httponly_cookie_and_not_in_the_body()
    {
        var email = $"c-{Guid.NewGuid():N}@example.com";
        var response = await Anonymous().PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(email, "Sam", Password, "Sam Farms"), Json);
        var cookie = RefreshCookieOf(response);

        Assert.NotNull(cookie);
        Assert.Contains("httponly", cookie!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("refresh", await response.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Refreshing_rotates_the_token_and_reusing_an_old_one_ends_the_session()
    {
        var (_, first) = await RegisterAsync();
        var client = NoCookies();

        var second = await client.SendAsync(Post("/api/v1/auth/refresh", first));
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var secondCookie = CookieValue(RefreshCookieOf(second)!);
        Assert.NotEqual(first, secondCookie);
        Assert.False(string.IsNullOrEmpty((await ReadAsync<AuthResponse>(second)).AccessToken));

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(Post("/api/v1/auth/refresh", first))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(Post("/api/v1/auth/refresh", secondCookie))).StatusCode);
    }

    [Fact]
    public async Task Logout_revokes_the_refresh_token()
    {
        var (_, cookie) = await RegisterAsync();
        var client = NoCookies();

        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(Post("/api/v1/auth/logout", cookie))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(Post("/api/v1/auth/refresh", cookie))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(Post("/api/v1/auth/refresh"))).StatusCode);
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account_even_for_the_right_password()
    {
        var (email, _) = await RegisterAsync();
        var client = Anonymous();

        for (var i = 0; i < User5; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, "wrong-password"), Json)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, Password), Json)).StatusCode);
    }

    private const int User5 = 5;

    [Fact]
    public async Task Changing_the_password_needs_the_current_one_and_ends_other_sessions()
    {
        var (email, oldCookie) = await RegisterAsync();
        var client = await LoginAsync(email);

        var wrong = await client.PostAsJsonAsync("/api/v1/auth/change-password", new ChangePasswordRequest("not-it-at-all", "Brand-new-pass-1"), Json);
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);

        var changed = await client.PostAsJsonAsync("/api/v1/auth/change-password", new ChangePasswordRequest(Password, "Brand-new-pass-1"), Json);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await NoCookies().SendAsync(Post("/api/v1/auth/refresh", oldCookie))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Anonymous().PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, Password), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Anonymous().PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, "Brand-new-pass-1"), Json)).StatusCode);
    }

    [Fact]
    public async Task An_owner_can_reset_a_team_members_password_and_the_member_must_change_it()
    {
        var owner = await OwnerAsync();
        var email = $"w-{Guid.NewGuid():N}@example.com";
        var created = await ReadAsync<TeamMemberDto>(await owner.PostAsJsonAsync("/api/v1/users", new CreateUserRequest(email, "Worker One", Password, UserRole.Worker), Json));

        var reset = await owner.PostAsJsonAsync($"/api/v1/users/{created.Id}/reset-password", new ResetPasswordRequest("Temp-pass-2026"), Json);
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await Anonymous().PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, Password), Json)).StatusCode);
        var login = await Anonymous().PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, "Temp-pass-2026"), Json);
        Assert.True((await ReadAsync<AuthResponse>(login)).User.MustChangePassword);

        var other = await OwnerAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync($"/api/v1/users/{created.Id}/reset-password", new ResetPasswordRequest("Temp-pass-2026"), Json)).StatusCode);

        var worker = await LoginAsync(email, "Temp-pass-2026");
        Assert.Equal(HttpStatusCode.Forbidden, (await worker.PostAsJsonAsync($"/api/v1/users/{created.Id}/reset-password", new ResetPasswordRequest("Temp-pass-2027"), Json)).StatusCode);
    }
}
