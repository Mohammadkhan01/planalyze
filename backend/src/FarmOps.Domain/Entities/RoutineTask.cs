using FarmOps.Domain.Common;

namespace FarmOps.Domain.Entities;

/// <summary>One recurring job on the farm's daily routine, for example "Clean the sheds, 06:00 to 08:00".</summary>
public sealed class RoutineTask : TenantEntity
{
    private RoutineTask() : base(Guid.Empty) { }

    public RoutineTask(Guid tenantId, Guid farmId, string title, TimeOnly start, TimeOnly end) : base(tenantId)
    {
        FarmId = farmId;
        Update(title, start, end);
    }

    public Guid FarmId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public TimeOnly StartTime { get; private set; }
    public TimeOnly EndTime { get; private set; }
    public bool IsActive { get; private set; } = true;

    public void Update(string title, TimeOnly start, TimeOnly end)
    {
        if (string.IsNullOrWhiteSpace(title)) throw new DomainException("A task needs a title.");
        if (title.Trim().Length > 120) throw new DomainException("A task title can have at most 120 characters.");
        if (end <= start) throw new DomainException("The end time must be after the start time.");
        Title = title.Trim();
        StartTime = start;
        EndTime = end;
    }

    /// <summary>Stops the task appearing on new days. Past completions are kept.</summary>
    public void Retire() => IsActive = false;
}
