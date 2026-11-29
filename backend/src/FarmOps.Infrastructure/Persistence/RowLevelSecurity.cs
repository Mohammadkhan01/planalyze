using System.Data.Common;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using FarmOps.Domain.Common;

namespace FarmOps.Infrastructure.Persistence;

/// <summary>
/// Optional second lock on tenant data, enforced by SQL Server itself. The EF query filters already keep businesses apart;
/// this makes the database refuse a cross-business row even if a future query forgets the filter.
/// Turn it on with Database:RowLevelSecurity=true. The script is built from the EF model, so it can never miss a table.
/// </summary>
public static class RowLevelSecurity
{
    public const string TenantKey = "TenantId";
    public const string BypassKey = "Bypass";

    public static IReadOnlyList<(string Schema, string Table)> TenantTables(IModel model) =>
        model.GetEntityTypes()
            .Where(t => typeof(ITenantOwned).IsAssignableFrom(t.ClrType) && t.GetTableName() is not null)
            .Select(t => (t.GetSchema() ?? "dbo", t.GetTableName()!))
            .Distinct()
            .OrderBy(t => t.Item2, StringComparer.Ordinal)
            .ToList();

    public static string BuildScript(IModel model)
    {
        var tables = TenantTables(model);
        var sb = new StringBuilder();
        sb.AppendLine("-- Row-level security for FarmOps. Generated from the EF model; do not edit by hand.");
        sb.AppendLine("-- The app sets SESSION_CONTEXT 'TenantId' on every connection. Requests with no signed-in user (login, register,");
        sb.AppendLine("-- token refresh) set 'Bypass' = 1 instead, because they have to look people up before a business is known.");
        sb.AppendLine();
        sb.AppendLine("IF SCHEMA_ID(N'security') IS NULL EXEC(N'CREATE SCHEMA security');");
        sb.AppendLine("GO");
        sb.AppendLine("IF EXISTS (SELECT 1 FROM sys.security_policies WHERE name = N'TenantPolicy' AND schema_id = SCHEMA_ID(N'security'))");
        sb.AppendLine("    DROP SECURITY POLICY security.TenantPolicy;");
        sb.AppendLine("GO");
        sb.AppendLine("CREATE OR ALTER FUNCTION security.fn_tenant_access(@TenantId uniqueidentifier)");
        sb.AppendLine("RETURNS TABLE WITH SCHEMABINDING AS");
        sb.AppendLine("RETURN SELECT 1 AS allowed");
        sb.AppendLine("WHERE @TenantId = TRY_CAST(SESSION_CONTEXT(N'TenantId') AS uniqueidentifier)");
        sb.AppendLine("   OR TRY_CAST(SESSION_CONTEXT(N'Bypass') AS int) = 1;");
        sb.AppendLine("GO");
        sb.AppendLine("CREATE SECURITY POLICY security.TenantPolicy");
        for (var i = 0; i < tables.Count; i++)
        {
            var (schema, table) = tables[i];
            var name = $"[{schema}].[{table}]";
            sb.AppendLine($"    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON {name},");
            sb.AppendLine($"    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON {name} AFTER INSERT,");
            sb.Append($"    ADD BLOCK PREDICATE security.fn_tenant_access(TenantId) ON {name} AFTER UPDATE");
            sb.AppendLine(i == tables.Count - 1 ? "" : ",");
        }
        sb.AppendLine("    WITH (STATE = ON);");
        sb.AppendLine("GO");
        return sb.ToString();
    }

    internal static async Task ApplyAsync(AppDbContext db, CancellationToken ct)
    {
        var batches = new List<StringBuilder> { new() };
        foreach (var line in BuildScript(db.Model).Split('\n').Select(l => l.TrimEnd('\r')))
        {
            if (line.Trim() == "GO") batches.Add(new StringBuilder());
            else if (!line.StartsWith("--", StringComparison.Ordinal)) batches[^1].AppendLine(line);
        }

        foreach (var batch in batches.Select(b => b.ToString().Trim()).Where(b => b.Length > 0))
            await db.Database.ExecuteSqlRawAsync(batch, ct);
    }
}

internal sealed class TenantSessionContextInterceptor : DbConnectionInterceptor
{
    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = Statement(eventData.Context, command);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var command = connection.CreateCommand();
        command.CommandText = Statement(eventData.Context, command);
        command.ExecuteNonQuery();
    }

    private static string Statement(DbContext? context, DbCommand command)
    {
        var tenant = (context as AppDbContext)?.TenantScope ?? Guid.Empty;
        var p = command.CreateParameter();
        p.ParameterName = "@v";
        if (tenant == Guid.Empty)
        {
            p.Value = 1;
            command.Parameters.Add(p);
            return $"EXEC sp_set_session_context @key = N'{RowLevelSecurity.BypassKey}', @value = @v;";
        }

        p.Value = tenant;
        command.Parameters.Add(p);
        return $"EXEC sp_set_session_context @key = N'{RowLevelSecurity.TenantKey}', @value = @v;";
    }
}

internal sealed class DatabaseHealthCheck(DbContextOptions<AppDbContext> options) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var db = new AppDbContext(options, new Probe());
            return await db.Database.CanConnectAsync(cancellationToken)
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Unhealthy("The database did not answer.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("The database check failed.", ex);
        }
    }

    private sealed class Probe : Application.Abstractions.ICurrentUser
    {
        public bool IsAuthenticated => false;
        public Guid UserId => Guid.Empty;
        public Guid TenantId => Guid.Empty;
        public Domain.Enums.UserRole Role => Domain.Enums.UserRole.Worker;
    }
}
