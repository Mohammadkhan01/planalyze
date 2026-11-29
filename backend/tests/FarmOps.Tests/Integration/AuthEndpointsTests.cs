using System.Net;
using System.Net.Http.Json;
using FarmOps.Application.Auth;
using FarmOps.Domain.Enums;

namespace FarmOps.Tests.Integration;

public sealed class AuthEndpointsTests(ApiFactory factory) : ApiTestBase(factory)
{
    [Fact]
    public async Task Register_creates_owner_and_login_works_case_insensitively()
    {
        var client = Anonymous();
        var email = $"a-{Guid.NewGuid():N}@example.com";

        var reg = await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(email, "Ada", Password, "Ada Farms"), Json);
        Assert.Equal(HttpStatusCode.Created, reg.StatusCode);
        var registered = await ReadAsync<AuthResponse>(reg);
        Assert.Equal(UserRole.Owner, registered.User.Role);
        Assert.Equal("Ada Farms", registered.User.TenantName);

        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email.ToUpperInvariant(), Password), Json);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Equal(registered.User.TenantId, (await ReadAsync<AuthResponse>(login)).User.TenantId);
    }

    [Fact]
    public async Task Duplicate_email_is_rejected()
    {
        var client = Anonymous();
        var request = new RegisterRequest($"dup-{Guid.NewGuid():N}@example.com", "Dup", Password, "Dup Farms");

        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/v1/auth/register", request, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/v1/auth/register", request, Json)).StatusCode);
    }

    [Fact]
    public async Task Wrong_password_returns_401()
    {
        var client = Anonymous();
        var email = $"w-{Guid.NewGuid():N}@example.com";
        await client.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(email, "W", Password, "W Farms"), Json);

        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, "nope-nope-nope"), Json);
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [Fact]
    public async Task Weak_password_fails_validation()
    {
        var response = await Anonymous().PostAsJsonAsync("/api/v1/auth/register",
            new RegisterRequest("short@example.com", "Short", "123", "Farm"), Json);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/v1/farms")]
    [InlineData("/api/v1/units")]
    [InlineData("/api/v1/cycles")]
    [InlineData("/api/v1/expenses")]
    [InlineData("/api/v1/sales")]
    [InlineData("/api/v1/users")]
    [InlineData("/api/v1/auth/me")]
    public async Task Protected_endpoints_require_token(string url)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Anonymous().GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task Tampered_token_is_rejected()
    {
        var client = await OwnerAsync();
        var token = client.DefaultRequestHeaders.Authorization!.Parameter!;
        client.DefaultRequestHeaders.Authorization = new("Bearer", token[..^3] + "abc");

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/farms")).StatusCode);
    }

    [Fact]
    public async Task Me_returns_the_profile()
    {
        var client = await OwnerAsync();
        var me = await ReadAsync<UserDto>(await client.GetAsync("/api/v1/auth/me"));
        Assert.Equal(UserRole.Owner, me.Role);
    }

    [Fact]
    public async Task Health_endpoint_is_public_and_security_headers_are_set()
    {
        var response = await Anonymous().GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
    }
}
