using System.Net;
using FarmOps.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FarmOps.Tests.Integration;

public sealed class HealthAndLoggingTests(ApiFactory factory) : ApiTestBase(factory)
{
    [Theory]
    [InlineData("/health")]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task Health_endpoints_answer_without_signing_in(string path) =>
        Assert.Equal(HttpStatusCode.OK, (await Anonymous().GetAsync(path)).StatusCode);

    [Fact]
    public async Task Every_response_carries_a_request_id_for_support()
    {
        var response = await Anonymous().GetAsync("/api/v1/farms");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Single(response.Headers.GetValues("X-Request-Id"));
    }
}

public sealed class ModelTests
{
    [Fact]
    public void The_migrations_match_the_model_so_nothing_is_missing_in_production()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer("Server=unused;Database=unused").Options;
        using var db = new AppDbContext(options, new Nobody());
        Assert.False(db.Database.HasPendingModelChanges(),
            "The model has changes with no migration. Run: dotnet ef migrations add <Name> --project src/FarmOps.Infrastructure --startup-project src/FarmOps.Api");
    }

    [Fact]
    public void Row_level_security_covers_every_table_that_holds_business_data()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer("Server=unused;Database=unused").Options;
        using var db = new AppDbContext(options, new Nobody());
        var script = RowLevelSecurity.BuildScript(db.Model);

        var tables = RowLevelSecurity.TenantTables(db.Model).Select(t => t.Table).ToList();
        Assert.Contains("Expenses", tables);
        Assert.Contains("Employees", tables);
        Assert.Contains("StockMovements", tables);
        Assert.DoesNotContain("RefreshTokens", tables);
        foreach (var table in tables)
            Assert.Contains($"ON [dbo].[{table}] AFTER INSERT", script);
    }

    [Fact]
    public void The_checked_in_security_script_is_up_to_date()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer("Server=unused;Database=unused").Options;
        using var db = new AppDbContext(options, new Nobody());
        var expected = RowLevelSecurity.BuildScript(db.Model).Replace("\r\n", "\n");

        var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../../docs/sql/row-level-security.sql"));
        if (Environment.GetEnvironmentVariable("UPDATE_RLS_SCRIPT") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, expected);
        }

        Assert.True(File.Exists(path), "Missing docs/sql/row-level-security.sql. Run the tests once with UPDATE_RLS_SCRIPT=1.");
        Assert.Equal(expected, File.ReadAllText(path).Replace("\r\n", "\n"));
    }

    private sealed class Nobody : FarmOps.Application.Abstractions.ICurrentUser
    {
        public bool IsAuthenticated => false;
        public Guid UserId => Guid.Empty;
        public Guid TenantId => Guid.Empty;
        public FarmOps.Domain.Enums.UserRole Role => FarmOps.Domain.Enums.UserRole.Worker;
    }
}
