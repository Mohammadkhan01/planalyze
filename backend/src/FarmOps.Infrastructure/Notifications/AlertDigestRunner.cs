using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using FarmOps.Application.Abstractions;
using FarmOps.Application.Features.Accounts;
using FarmOps.Application.Features.Alerts;
using FarmOps.Application.Features.Notifications;
using FarmOps.Domain.Entities;
using FarmOps.Domain.Enums;
using FarmOps.Infrastructure.Persistence;

namespace FarmOps.Infrastructure.Notifications;

public sealed record DigestRunSummary(int Sent, int Failed, int Skipped);

/// <summary>
/// Once a day, tells each person who asked for it what needs attention on the farm, by SMS or WhatsApp. It works as that person
/// would (a worker's summary never includes money), and a unique row per person per day stops it ever sending twice.
/// </summary>
public sealed class AlertDigestRunner(
    IServiceScopeFactory scopes, IClock clock, IOptions<NotificationOptions> options, ILogger<AlertDigestRunner> logger)
{
    private const int MaxAttempts = 3;
    private static readonly TimeSpan PendingGrace = TimeSpan.FromMinutes(15);

    public async Task<DigestRunSummary> RunAsync(CancellationToken ct)
    {
        var now = clock.LocalNow;
        var settings = options.Value;
        if (now.Hour < settings.DigestHour || now.Hour > settings.DigestLastHour) return new DigestRunSummary(0, 0, 0);

        using var scope = scopes.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<IMessageSender>();
        if (!sender.IsReady) return new DigestRunSummary(0, 0, 0);

        var dbOptions = scope.ServiceProvider.GetRequiredService<DbContextOptions<AppDbContext>>();
        List<User> people;
        await using (var system = new AppDbContext(dbOptions, new BackgroundUser(Guid.Empty, Guid.Empty, UserRole.Worker, false)))
        {
            people = await system.Users.AsNoTracking().Where(u => u.AlertChannel != AlertChannel.None && u.Phone != null).ToListAsync(ct);
        }

        int sent = 0, failed = 0, skipped = 0;
        foreach (var person in people)
        {
            try
            {
                switch (await SendOneAsync(dbOptions, sender, person, DateOnly.FromDateTime(now), ct))
                {
                    case NotificationStatus.Sent: sent++; break;
                    case NotificationStatus.Failed: failed++; break;
                    default: skipped++; break;
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                failed++;
                logger.LogError(ex, "The daily summary for user {UserId} failed", person.Id);
            }
        }
        if (sent + failed > 0) logger.LogInformation("Daily summaries: {Sent} sent, {Failed} failed, {Skipped} skipped", sent, failed, skipped);
        return new DigestRunSummary(sent, failed, skipped);
    }

    private async Task<NotificationStatus> SendOneAsync(DbContextOptions<AppDbContext> dbOptions, IMessageSender sender, User person, DateOnly today, CancellationToken ct)
    {
        var identity = new BackgroundUser(person.TenantId, person.Id, person.Role, true);
        await using var db = new AppDbContext(dbOptions, identity);
        var nowUtc = clock.UtcNow;

        var log = await db.NotificationLogs.FirstOrDefaultAsync(l => l.UserId == person.Id && l.Date == today && l.Kind == NotificationLog.DigestKind, ct);
        if (log is null)
        {
            log = new NotificationLog(person.TenantId, person.Id, today, NotificationLog.DigestKind, person.AlertChannel, nowUtc);
            log.Begin(person.AlertChannel, nowUtc);
            db.NotificationLogs.Add(log);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                return NotificationStatus.Skipped;
            }
        }
        else
        {
            var stuck = log.Status == NotificationStatus.Pending && log.StartedAtUtc <= nowUtc - PendingGrace;
            if ((log.Status != NotificationStatus.Failed && !stuck) || log.Attempts >= MaxAttempts) return NotificationStatus.Skipped;
            log.Begin(person.AlertChannel, nowUtc);
            await db.SaveChangesAsync(ct);
        }

        var alerts = new AlertService(db, identity, clock, new SupplierService(db, identity, clock));
        var farms = await db.Farms.AsNoTracking().OrderBy(f => f.Name).ToListAsync(ct);
        var perFarm = new List<FarmAlerts>();
        foreach (var farm in farms)
        {
            var result = await alerts.ListAsync(farm.Id, ct);
            if (result.IsSuccess && result.Value!.Count > 0) perFarm.Add(new FarmAlerts(farm.Name, result.Value));
        }

        var total = AlertMessages.Count(perFarm);
        if (total == 0)
        {
            log.MarkSkipped("Nothing needs attention.");
            await db.SaveChangesAsync(ct);
            return NotificationStatus.Skipped;
        }

        var business = await db.Tenants.AsNoTracking().Where(t => t.Id == person.TenantId).Select(t => t.Name).FirstOrDefaultAsync(ct) ?? "";
        var text = AlertMessages.Compose(person.AlertLanguage, business, today, perFarm);
        var sentResult = await sender.SendAsync(person.AlertChannel, person.Phone!, text, ct);
        if (sentResult.Sent) log.MarkSent(total); else log.MarkFailed(sentResult.Error ?? "The message could not be sent.");
        await db.SaveChangesAsync(ct);
        return log.Status;
    }

    private sealed class BackgroundUser(Guid tenantId, Guid userId, UserRole role, bool authenticated) : ICurrentUser
    {
        public bool IsAuthenticated => authenticated;
        public Guid UserId => userId;
        public Guid TenantId => tenantId;
        public UserRole Role => role;
    }
}

/// <summary>Checks for summaries to send every few minutes while the app is running. Only started when a provider is configured.</summary>
public sealed class AlertDigestWorker(AlertDigestRunner runner, IOptions<NotificationOptions> options, ILogger<AlertDigestWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Daily summaries by {Provider} are on, from {Hour}:00", options.Value.Provider, options.Value.DigestHour);
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
            using var timer = new PeriodicTimer(TimeSpan.FromMinutes(10));
            do
            {
                try
                {
                    await runner.RunAsync(stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(ex, "Checking for daily summaries failed");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
        }
    }
}
