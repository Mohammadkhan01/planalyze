using FarmOps.Domain.Common;

namespace FarmOps.Domain.Entities;

/// <summary>A task ticked off on one day. There is at most one per task per day.</summary>
public sealed class RoutineCompletion : TenantEntity
{
    private RoutineCompletion() : base(Guid.Empty) { }

    public RoutineCompletion(Guid tenantId, Guid taskId, DateOnly date, Guid completedByUserId, string completedByName, DateTime completedAtUtc)
        : base(tenantId)
    {
        TaskId = taskId;
        Date = date;
        CompletedByUserId = completedByUserId;
        CompletedByName = completedByName;
        CompletedAtUtc = completedAtUtc;
    }

    public Guid TaskId { get; private set; }
    public DateOnly Date { get; private set; }
    public Guid CompletedByUserId { get; private set; }
    public string CompletedByName { get; private set; } = string.Empty;
    public DateTime CompletedAtUtc { get; private set; }
}
