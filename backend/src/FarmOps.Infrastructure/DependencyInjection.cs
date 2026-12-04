using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using FarmOps.Application.Abstractions;
using FarmOps.Application.Features.Ai;
using FarmOps.Application.Features.Notifications;
using FarmOps.Infrastructure.Notifications;
using FarmOps.Infrastructure.Ai;
using FarmOps.Infrastructure.Common;
using FarmOps.Infrastructure.Persistence;
using FarmOps.Infrastructure.Security;

namespace FarmOps.Infrastructure;

public static class DependencyInjection
{
    public const string SqlServer = "SqlServer";
    public const string Sqlite = "Sqlite";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        services.AddOptions<JwtOptions>().Bind(config.GetSection(JwtOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<AiOptions>().Bind(config.GetSection(AiOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<ExpenseDraftOptions>().Bind(config.GetSection(AiOptions.SectionName));

        var provider = config["Database:Provider"] ?? SqlServer;
        var connectionString = config.GetConnectionString("Default")
                               ?? throw new InvalidOperationException("ConnectionStrings:Default is not configured.");

        var rowLevelSecurity = config.GetValue("Database:RowLevelSecurity", false);
        if (rowLevelSecurity && provider.Equals(Sqlite, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Database:RowLevelSecurity needs SQL Server.");

        services.AddDbContext<AppDbContext>(opt =>
        {
            if (provider.Equals(Sqlite, StringComparison.OrdinalIgnoreCase))
                opt.UseSqlite(connectionString);
            else
                opt.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure());

            if (rowLevelSecurity) opt.AddInterceptors(new TenantSessionContextInterceptor());
        });
        services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());

        var timeZone = SystemClock.Resolve(config["App:TimeZone"]);
        services.AddSingleton<IClock>(new SystemClock(timeZone));
        services.AddSingleton<IPasswordService, PasswordService>();
        services.AddSingleton<ITokenService, JwtTokenService>();
        services.AddOptions<PasskeyOptions>().Bind(config.GetSection(PasskeyOptions.SectionName));
        services.AddSingleton<IPasskeyProtocol, Fido2PasskeyProtocol>();

        var storagePath = config["Storage:Path"];
        if (string.Equals(config["Storage:Provider"], "Disk", StringComparison.OrdinalIgnoreCase))
            services.AddSingleton<IBillStorage>(new DiskBillStorage(Path.GetFullPath(string.IsNullOrWhiteSpace(storagePath) ? "App_Data/bills" : storagePath)));
        else
            services.AddSingleton<IBillStorage, DatabaseBillStorage>();

        services.AddOptions<NotificationOptions>().Bind(config.GetSection(NotificationOptions.SectionName));
        services.AddHttpClient<TwilioMessageSender>(client => client.BaseAddress = new Uri("https://api.twilio.com/"));
        services.AddScoped<IMessageSender>(sp =>
            string.Equals(sp.GetRequiredService<IOptions<NotificationOptions>>().Value.Provider, "Twilio", StringComparison.OrdinalIgnoreCase)
                ? sp.GetRequiredService<TwilioMessageSender>()
                : new NoMessageSender());
        services.AddSingleton<AlertDigestRunner>();
        if (string.Equals(config[$"{NotificationOptions.SectionName}:Provider"], "Twilio", StringComparison.OrdinalIgnoreCase))
            services.AddHostedService<AlertDigestWorker>();

        services.AddExpenseExtractor();
        return services;
    }

    private static IServiceCollection AddExpenseExtractor(this IServiceCollection services)
    {
        services.AddSingleton<HeuristicExpenseExtractor>();

        services.AddHttpClient<OpenAiExpenseExtractor>((sp, client) =>
        {
            var ai = sp.GetRequiredService<IOptions<AiOptions>>().Value;
            client.BaseAddress = new Uri(ai.BaseUrl.EndsWith('/') ? ai.BaseUrl : ai.BaseUrl + "/");
            client.Timeout = TimeSpan.FromSeconds(ai.TimeoutSeconds);
            if (!string.IsNullOrWhiteSpace(ai.ApiKey))
                client.DefaultRequestHeaders.Authorization = new("Bearer", ai.ApiKey);
        });

        services.AddScoped<IExpenseExtractor>(sp =>
        {
            var heuristic = sp.GetRequiredService<HeuristicExpenseExtractor>();
            if (!sp.GetRequiredService<IOptions<AiOptions>>().Value.UseOpenAi)
                return heuristic;

            return new ResilientExpenseExtractor(
                sp.GetRequiredService<OpenAiExpenseExtractor>(),
                heuristic,
                sp.GetRequiredService<ILogger<ResilientExpenseExtractor>>());
        });

        return services;
    }

    public static async Task InitializeDatabaseAsync(this IServiceProvider services, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        if (db.Database.IsSqlite())
            await db.Database.EnsureCreatedAsync(ct);
        else
            await db.Database.MigrateAsync(ct);

        if (services.GetRequiredService<IConfiguration>().GetValue("Database:RowLevelSecurity", false))
            await RowLevelSecurity.ApplyAsync(db, ct);
    }

    public static async Task SeedDemoDataAsync(this IServiceProvider services, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        await DemoDataSeeder.SeedAsync(
            scope.ServiceProvider.GetRequiredService<DbContextOptions<AppDbContext>>(),
            scope.ServiceProvider.GetRequiredService<IPasswordService>(),
            scope.ServiceProvider.GetRequiredService<IClock>(),
            ct);
    }
}
