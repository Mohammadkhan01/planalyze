using FarmOps.Domain.Common;
using FarmOps.Domain.Enums;

namespace FarmOps.Domain.Entities;

/// <summary>
/// One message the app tried to send to one person on one day. The unique (user, date, kind) row is also the lock that
/// stops a daily summary going out twice when the server restarts or two copies are running.
/// </summary>
public sealed class NotificationLog : TenantEntity
{
    public const string DigestKind = "digest";
    public const string TestKind = "test";

    private NotificationLog() : base(Guid.Empty) { }

    public NotificationLog(Guid tenantId, Guid userId, DateOnly date, string kind, AlertChannel channel, DateTime nowUtc) : base(tenantId)
    {
        UserId = userId;
        Date = date;
        Kind = kind;
        Channel = channel;
        StartedAtUtc = nowUtc;
    }

    public Guid UserId { get; private set; }
    public DateOnly Date { get; private set; }
    public string Kind { get; private set; } = string.Empty;
    public AlertChannel Channel { get; private set; }
    public NotificationStatus Status { get; private set; } = NotificationStatus.Pending;
    public int Attempts { get; private set; }
    public int AlertCount { get; private set; }
    public string? Detail { get; private set; }
    public DateTime StartedAtUtc { get; private set; }

    public void Begin(AlertChannel channel, DateTime nowUtc)
    {
        Channel = channel;
        Status = NotificationStatus.Pending;
        Attempts++;
        StartedAtUtc = nowUtc;
        Detail = null;
    }

    public void MarkSent(int alerts) { Status = NotificationStatus.Sent; AlertCount = alerts; Detail = null; }

    public void MarkFailed(string reason) { Status = NotificationStatus.Failed; Detail = Trim(reason); }

    public void MarkSkipped(string reason) { Status = NotificationStatus.Skipped; Detail = Trim(reason); }

    private static string Trim(string s) => s.Length <= 300 ? s : s[..300];
}
