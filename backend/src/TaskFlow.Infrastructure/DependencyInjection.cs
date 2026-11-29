using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TaskFlow.Application.Abstractions;
using TaskFlow.Infrastructure.Ai;
using TaskFlow.Infrastructure.Common;
using TaskFlow.Infrastructure.Persistence;
using TaskFlow.Infrastructure.Persistence.Repositories;
using TaskFlow.Infrastructure.Security;

namespace TaskFlow.Infrastructure;

public static class DependencyInjection
{
    public const string SqlServer = "SqlServer";
    public const string Sqlite = "Sqlite";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        services.AddOptions<JwtOptions>().Bind(config.GetSection(JwtOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<AiOptions>().Bind(config.GetSection(AiOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();

        var provider = config["Database:Provider"] ?? SqlServer;
        var connectionString = config.GetConnectionString("Default")
                               ?? throw new InvalidOperationException("ConnectionStrings:Default is not configured.");

        services.AddDbContext<AppDbContext>(opt =>
        {
            if (provider.Equals(Sqlite, StringComparison.OrdinalIgnoreCase))
                opt.UseSqlite(connectionString);
            else
                opt.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure());
        });

        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<ITaskRepository, TaskRepository>();

        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<IPasswordService, PasswordService>();
        services.AddSingleton<ITokenService, JwtTokenService>();

        services.AddAiAssistant();
        return services;
    }

    private static IServiceCollection AddAiAssistant(this IServiceCollection services)
    {
        services.AddSingleton<HeuristicTaskAssistant>();

        services.AddHttpClient<OpenAiTaskAssistant>((sp, client) =>
        {
            var ai = sp.GetRequiredService<IOptions<AiOptions>>().Value;
            client.BaseAddress = new Uri(ai.BaseUrl.EndsWith('/') ? ai.BaseUrl : ai.BaseUrl + "/");
            client.Timeout = TimeSpan.FromSeconds(ai.TimeoutSeconds);
            if (!string.IsNullOrWhiteSpace(ai.ApiKey))
                client.DefaultRequestHeaders.Authorization = new("Bearer", ai.ApiKey);
        });

        services.AddScoped<ITaskAssistant>(sp =>
        {
            var heuristic = sp.GetRequiredService<HeuristicTaskAssistant>();
            if (!sp.GetRequiredService<IOptions<AiOptions>>().Value.UseOpenAi)
                return heuristic;

            return new ResilientTaskAssistant(
                sp.GetRequiredService<OpenAiTaskAssistant>(),
                heuristic,
                sp.GetRequiredService<ILogger<ResilientTaskAssistant>>());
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
    }
}
