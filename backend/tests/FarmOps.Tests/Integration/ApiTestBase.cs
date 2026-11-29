using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FarmOps.Application.Auth;
using FarmOps.Application.Features.Cycles;
using FarmOps.Application.Features.Expenses;
using FarmOps.Application.Features.Farms;
using FarmOps.Application.Features.Users;
using FarmOps.Domain.Enums;

namespace FarmOps.Tests.Integration;

public abstract class ApiTestBase(ApiFactory factory) : IClassFixture<ApiFactory>
{
    public const string Password = "Sup3r-secret!";

    protected static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    protected HttpClient Anonymous() => factory.CreateClient();

    protected async Task<HttpClient> OwnerAsync(string? email = null)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/register",
            new RegisterRequest(email ?? $"owner-{Guid.NewGuid():N}@example.com", "Test Owner", Password, "Test Farms Ltd"), Json);
        response.EnsureSuccessStatusCode();
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>(Json);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
        return client;
    }

    protected async Task<HttpClient> LoginAsync(string email, string password = Password)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, password), Json);
        response.EnsureSuccessStatusCode();
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>(Json);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
        return client;
    }

    protected async Task<HttpClient> MemberAsync(HttpClient owner, UserRole role)
    {
        var email = $"{role.ToString().ToLowerInvariant()}-{Guid.NewGuid():N}@example.com";
        var created = await owner.PostAsJsonAsync("/api/v1/users", new CreateUserRequest(email, "Team Member", Password, role), Json);
        created.EnsureSuccessStatusCode();
        return await LoginAsync(email);
    }

    protected static async Task<T> ReadAsync<T>(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<T>(Json))!;

    protected static async Task<FarmDto> CreateFarmAsync(HttpClient client, string name = "Green Valley")
    {
        var response = await client.PostAsJsonAsync("/api/v1/farms", new FarmRequest(name, "Mymensingh"), Json);
        response.EnsureSuccessStatusCode();
        return await ReadAsync<FarmDto>(response);
    }

    protected static async Task<UnitDto> CreateUnitAsync(HttpClient client, Guid farmId, string name, UnitType type = UnitType.Pond, decimal? area = null)
    {
        var response = await client.PostAsJsonAsync("/api/v1/units", new UnitRequest(farmId, name, type, area), Json);
        response.EnsureSuccessStatusCode();
        return await ReadAsync<UnitDto>(response);
    }

    protected static async Task<CycleDto> StartCycleAsync(
        HttpClient client, Guid unitId, EnterpriseType type, string name, DateOnly start, decimal? head = null)
    {
        var response = await client.PostAsJsonAsync("/api/v1/cycles", new StartCycleRequest(unitId, type, name, start, head), Json);
        response.EnsureSuccessStatusCode();
        return await ReadAsync<CycleDto>(response);
    }

    protected static CreateExpenseRequest Expense(
        Guid farmId, decimal amount, DateOnly date, string category = "Electricity",
        ExpenseScope scope = ExpenseScope.Farm, Guid? unitId = null, Guid? cycleId = null, EnterpriseType? enterprise = null,
        DateOnly? from = null, DateOnly? to = null, ExpenseNature nature = ExpenseNature.Operating,
        AllocationMethod method = AllocationMethod.Equal, Guid? id = null) =>
        new(id, farmId, scope, enterprise, unitId, cycleId, category, nature, method, amount, date, from, to, null, null);

    protected static async Task<ExpenseDto> AddExpenseAsync(HttpClient client, CreateExpenseRequest request)
    {
        var response = await client.PostAsJsonAsync("/api/v1/expenses", request, Json);
        response.EnsureSuccessStatusCode();
        return await ReadAsync<ExpenseDto>(response);
    }
}
