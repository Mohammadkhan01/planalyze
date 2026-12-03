using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using FarmOps.Application.Abstractions;
using FarmOps.Application.Common;
using FarmOps.Domain.Common;
using FarmOps.Domain.Entities;
using FarmOps.Domain.Enums;

namespace FarmOps.Application.Features.Notifications;

public sealed record NotificationSettingsRequest(
    [StringLength(30)] string? Phone,
    [EnumDataType(typeof(AlertChannel))] AlertChannel Channel,
    [RegularExpression("^(en|bn)$")] string Language);

public sealed record NotificationHistoryDto(DateOnly Date, string Kind, AlertChannel Channel, NotificationStatus Status, int AlertCount, string? Detail);

public sealed record NotificationSettingsDto(
    string? Phone, AlertChannel Channel, string Language, bool ProviderReady, string Provider, int DigestHour,
    IReadOnlyList<NotificationHistoryDto> Recent);

public interface INotificationService
{
    Task<Result<NotificationSettingsDto>> GetAsync(CancellationToken ct);
    Task<Result<NotificationSettingsDto>> UpdateAsync(NotificationSettingsRequest request, CancellationToken ct);
    Task<Result> UpdateMemberAsync(Guid userId, NotificationSettingsRequest request, CancellationToken ct);
    Task<Result<NotificationHistoryDto>> SendTestAsync(CancellationToken ct);
}

public sealed class NotificationService(
    IAppDbContext db, ICurrentUser currentUser, IClock clock, IMessageSender sender, IOptions<NotificationOptions> options) : INotificationService
{
    private const int TestsPerDay = 5;
    private NotificationOptions Options => options.Value;

    public async Task<Result<NotificationSettingsDto>> GetAsync(CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == currentUser.UserId && u.TenantId == currentUser.TenantId, ct);
        return user is null ? Errors.NotFound("User not found.") : Result<NotificationSettingsDto>.Success(await ToDtoAsync(user, ct));
    }

    public async Task<Result<NotificationSettingsDto>> UpdateAsync(NotificationSettingsRequest r, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == currentUser.UserId && u.TenantId == currentUser.TenantId, ct);
        if (user is null) return Errors.NotFound("User not found.");
        if (Apply(user, r) is { } error) return error;
        await db.SaveChangesAsync(ct);
        return Result<NotificationSettingsDto>.Success(await ToDtoAsync(user, ct));
    }

    public async Task<Result> UpdateMemberAsync(Guid userId, NotificationSettingsRequest r, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId && u.TenantId == currentUser.TenantId, ct);
        if (user is null) return Result.Failure(Errors.NotFound("Team member not found."));
        if (Apply(user, r) is { } error) return Result.Failure(error);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result<NotificationHistoryDto>> SendTestAsync(CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == currentUser.UserId && u.TenantId == currentUser.TenantId, ct);
        if (user is null) return Errors.NotFound("User not found.");
        if (user.Phone is null || user.AlertChannel == AlertChannel.None) return Errors.Rule("Save a phone number and choose SMS or WhatsApp first.");
        if (!sender.IsReady) return Errors.Unavailable("Sending messages is not set up on this server yet. Ask whoever runs it to add the provider details.");

        var today = clock.Today;
        var sentToday = await db.NotificationLogs.CountAsync(l => l.UserId == user.Id && l.Kind == NotificationLog.TestKind && l.Date == today, ct);
        if (sentToday >= TestsPerDay) return Errors.Rule("You have sent enough test messages for today. Try again tomorrow.");

        var log = new NotificationLog(currentUser.TenantId, user.Id, today, NotificationLog.TestKind, user.AlertChannel, clock.UtcNow);
        log.Begin(user.AlertChannel, clock.UtcNow);
        db.NotificationLogs.Add(log);
        await db.SaveChangesAsync(ct);

        var result = await sender.SendAsync(user.AlertChannel, user.Phone, AlertMessages.Test(user.AlertLanguage), ct);
        if (result.Sent) log.MarkSent(0); else log.MarkFailed(result.Error ?? "The message could not be sent.");
        await db.SaveChangesAsync(ct);
        return Result<NotificationHistoryDto>.Success(ToDto(log));
    }

    private Error? Apply(User user, NotificationSettingsRequest r)
    {
        string? phone = null;
        if (!string.IsNullOrWhiteSpace(r.Phone))
        {
            phone = PhoneNumber.Normalize(r.Phone, Options.DefaultCountryCode);
            if (phone is null) return Errors.Validation("Enter the phone number with its country code, for example +8801712345678.");
        }
        try
        {
            user.SetAlerts(phone, r.Channel, r.Language);
        }
        catch (DomainException ex)
        {
            return Errors.Validation(ex.Message);
        }
        return null;
    }

    private async Task<NotificationSettingsDto> ToDtoAsync(User user, CancellationToken ct)
    {
        var recent = await db.NotificationLogs.AsNoTracking().Where(l => l.UserId == user.Id)
            .OrderByDescending(l => l.StartedAtUtc).Take(8).ToListAsync(ct);
        return new NotificationSettingsDto(user.Phone, user.AlertChannel, user.AlertLanguage, sender.IsReady, sender.Provider, Options.DigestHour,
            recent.Select(ToDto).ToList());
    }

    private static NotificationHistoryDto ToDto(NotificationLog l) => new(l.Date, l.Kind, l.Channel, l.Status, l.AlertCount, l.Detail);
}
