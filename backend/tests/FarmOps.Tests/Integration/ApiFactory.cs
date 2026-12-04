using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.SqlClient;
using Microsoft.AspNetCore.Mvc.Testing;

namespace FarmOps.Tests.Integration;

public class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"farmops-test-{Guid.NewGuid():N}.db");

    /// <summary>
    /// Set FARMOPS_TEST_SQLSERVER to a SQL Server connection string to run the whole suite against SQL Server through the real
    /// migrations. Each test class gets its own throwaway database. Without it the suite runs on SQLite.
    /// </summary>
    private static readonly string? SqlServerBase = Environment.GetEnvironmentVariable("FARMOPS_TEST_SQLSERVER");

    private readonly string _sqlDatabase = $"FarmOpsTest_{Guid.NewGuid():N}";

    private string? SqlServerConnection => SqlServerBase is null
        ? null
        : new SqlConnectionStringBuilder(SqlServerBase) { InitialCatalog = _sqlDatabase, TrustServerCertificate = true }.ConnectionString;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Database:Provider", SqlServerBase is null ? "Sqlite" : "SqlServer");
        builder.UseSetting("ConnectionStrings:Default", SqlServerConnection ?? $"Data Source={_dbPath}");
        if (Environment.GetEnvironmentVariable("FARMOPS_TEST_RLS") == "1")
            builder.UseSetting("Database:RowLevelSecurity", "true");
        builder.UseSetting("Jwt:SigningKey", "integration-test-signing-key-0123456789abcdef");
        builder.UseSetting("App:TimeZone", TestClock.ZoneId);
        builder.UseSetting("Passkeys:RelyingPartyId", "localhost");
        builder.UseSetting("Passkeys:Origins:0", TestAuthenticator.Origin);
        builder.UseSetting("Ai:Provider", "Heuristic");
        builder.UseSetting("RateLimiting:AuthPerMinute", "1000");
        builder.UseSetting("RateLimiting:AiPerMinute", "1000");
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        DropSqlServerDatabase();
        foreach (var f in new[] { _dbPath, _dbPath + "-wal", _dbPath + "-shm" })
            if (File.Exists(f)) File.Delete(f);
    }

    private void DropSqlServerDatabase()
    {
        if (SqlServerBase is null) return;
        SqlConnection.ClearAllPools();
        using var master = new SqlConnection(new SqlConnectionStringBuilder(SqlServerBase) { InitialCatalog = "master", TrustServerCertificate = true }.ConnectionString);
        master.Open();
        using var drop = master.CreateCommand();
        drop.CommandText = $"IF DB_ID(N'{_sqlDatabase}') IS NOT NULL BEGIN ALTER DATABASE [{_sqlDatabase}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_sqlDatabase}]; END";
        drop.ExecuteNonQuery();
    }
}
