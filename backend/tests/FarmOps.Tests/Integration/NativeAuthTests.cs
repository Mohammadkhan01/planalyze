using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FarmOps.Application.Auth;

namespace FarmOps.Tests.Integration;

/// <summary>The mobile app keeps its refresh token in the phone's secure storage and sends it in the body, not as a cookie.</summary>
public sealed class NativeAuthTests(ApiFactory factory) : ApiTestBase(factory)
{
    private const string Header = "X-FarmOps-Client";

    private HttpClient Native()
    {
        var client = factory.CreateClient(new() { HandleCookies = false });
        client.DefaultRequestHeaders.Add(Header, "native");
        return client;
    }

    private HttpClient Browser() => factory.CreateClient(new() { HandleCookies = false });

    private static string[] Cookies(HttpResponseMessage r) =>
        r.Headers.TryGetValues("Set-Cookie", out var v) ? v.ToArray() : [];

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r) =>
        JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

    private async Task<(string Email, string Refresh)> RegisterNativeAsync(HttpClient client)
    {
        var email = $"n-{Guid.NewGuid():N}@example.com";
        var response = await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(email, "Nur", Password, "Nur Farms"), Json);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (email, (await BodyAsync(response)).GetProperty("refreshToken").GetString()!);
    }

    [Fact]
    public async Task The_app_gets_its_refresh_token_in_the_body_and_no_cookie()
    {
        var client = Native();
        var (email, _) = await RegisterNativeAsync(client);

        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, Password), Json);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Empty(Cookies(login));
        var body = await BodyAsync(login);
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("refreshToken").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("accessToken").GetString()));
    }

    [Fact]
    public async Task A_browser_never_sees_the_refresh_token_in_the_body()
    {
        var client = Browser();
        var email = $"b-{Guid.NewGuid():N}@example.com";
        var register = await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(email, "Bo", Password, "Bo Farms"), Json);

        Assert.False((await BodyAsync(register)).TryGetProperty("refreshToken", out _));
        Assert.Contains(Cookies(register), c => c.StartsWith("farmops_refresh=") && c.Contains("httponly", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task The_token_can_be_swapped_and_each_swap_returns_a_new_one()
    {
        var client = Native();
        var (_, first) = await RegisterNativeAsync(client);

        var refreshed = await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(first), Json);
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        Assert.Empty(Cookies(refreshed));
        var second = (await BodyAsync(refreshed)).GetProperty("refreshToken").GetString()!;
        Assert.NotEqual(first, second);

        var again = await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(second), Json);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
    }

    [Fact]
    public async Task A_used_token_is_refused_and_ends_the_whole_chain()
    {
        var client = Native();
        var (_, first) = await RegisterNativeAsync(client);
        var second = (await BodyAsync(await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(first), Json))).GetProperty("refreshToken").GetString()!;

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(first), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(second), Json)).StatusCode);
    }

    [Fact]
    public async Task Signing_out_revokes_the_token()
    {
        var client = Native();
        var (_, token) = await RegisterNativeAsync(client);

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/auth/logout", new RefreshRequest(token), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(token), Json)).StatusCode);
    }

    [Fact]
    public async Task Asking_for_the_body_form_with_only_a_cookie_does_not_leak_the_token()
    {
        var browser = Browser();
        var email = $"x-{Guid.NewGuid():N}@example.com";
        var register = await browser.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(email, "Xi", Password, "Xi Farms"), Json);
        var cookie = Cookies(register).Single(c => c.StartsWith("farmops_refresh=")).Split(';')[0];

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh") { Content = JsonContent.Create(new { }) };
        request.Headers.Add(Header, "native");
        request.Headers.Add("Cookie", cookie);
        var response = await browser.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False((await BodyAsync(response)).TryGetProperty("refreshToken", out _));
        Assert.Contains(Cookies(response), c => c.StartsWith("farmops_refresh="));
    }

    [Fact]
    public async Task A_garbage_token_is_refused()
    {
        var response = await Native().PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest("not-a-token"), Json);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
