using System.Net;
using System.Net.Http.Json;
using TaskFlow.Application.Auth;

namespace TaskFlow.Tests.Integration;

public sealed class AuthEndpointsTests(ApiFactory factory) : ApiTestBase(factory)
{
    [Fact]
    public async Task Register_then_login_returns_token()
    {
        var client = Anonymous();
        var email = $"a-{Guid.NewGuid():N}@example.com";

        var reg = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(email, "Ada", "Sup3r-secret!"), Json);
        Assert.Equal(HttpStatusCode.Created, reg.StatusCode);

        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email.ToUpperInvariant(), "Sup3r-secret!"), Json);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var body = await ReadAsync<AuthResponse>(login);
        Assert.False(string.IsNullOrWhiteSpace(body.AccessToken));
        Assert.Equal(email, body.User.Email);
    }

    [Fact]
    public async Task Duplicate_email_is_rejected()
    {
        var client = Anonymous();
        var email = $"dup-{Guid.NewGuid():N}@example.com";
        var request = new RegisterRequest(email, "Dup", "Sup3r-secret!");

        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/auth/register", request, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/auth/register", request, Json)).StatusCode);
    }

    [Fact]
    public async Task Wrong_password_returns_401()
    {
        var client = Anonymous();
        var email = $"w-{Guid.NewGuid():N}@example.com";
        await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(email, "W", "Sup3r-secret!"), Json);

        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, "nope-nope-nope"), Json);
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [Fact]
    public async Task Weak_password_fails_validation()
    {
        var response = await Anonymous().PostAsJsonAsync("/api/auth/register",
            new RegisterRequest("short@example.com", "Short", "123"), Json);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/tasks")]
    [InlineData("/api/tasks/stats")]
    [InlineData("/api/auth/me")]
    public async Task Protected_endpoints_require_token(string url)
    {
        var response = await Anonymous().GetAsync(url);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Tampered_token_is_rejected()
    {
        var client = await AuthenticatedClientAsync();
        var token = client.DefaultRequestHeaders.Authorization!.Parameter!;
        client.DefaultRequestHeaders.Authorization = new("Bearer", token[..^3] + "abc");

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/tasks")).StatusCode);
    }

    [Fact]
    public async Task Health_endpoint_is_public()
    {
        Assert.Equal(HttpStatusCode.OK, (await Anonymous().GetAsync("/health")).StatusCode);
    }
}
