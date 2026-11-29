using TaskFlow.Domain.Common;
using TaskFlow.Domain.Enums;

namespace TaskFlow.Domain.Entities;

public sealed class TaskItem : Entity
{
    public const int MaxTitleLength = 200;
    public const int MaxDescriptionLength = 4000;

    private readonly List<Subtask> _subtasks = [];

    private TaskItem() { }

    public TaskItem(Guid ownerId, string title, string? description, TaskPriority priority, DateTime? dueDateUtc)
    {
        OwnerId = ownerId;
        Update(title, description, priority, dueDateUtc);
    }

    public Guid OwnerId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public TaskItemStatus Status { get; private set; } = TaskItemStatus.Todo;
    public TaskPriority Priority { get; private set; } = TaskPriority.Medium;
    public DateTime? DueDateUtc { get; private set; }
    public string? AiSummary { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; } = DateTime.UtcNow;

    public IReadOnlyCollection<Subtask> Subtasks => _subtasks;

    public void Update(string title, string? description, TaskPriority priority, DateTime? dueDateUtc)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new ArgumentException("Title is required.", nameof(title));

        Title = title.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        Priority = priority;
        DueDateUtc = dueDateUtc;
        Touch();
    }

    public void ChangeStatus(TaskItemStatus status)
    {
        Status = status;
        Touch();
    }

    public void SetAiSummary(string? summary)
    {
        AiSummary = string.IsNullOrWhiteSpace(summary) ? null : summary.Trim();
        Touch();
    }

    public Subtask AddSubtask(string title)
    {
        var subtask = new Subtask(Id, title);
        _subtasks.Add(subtask);
        Touch();
        return subtask;
    }

    public bool ToggleSubtask(Guid subtaskId, bool isDone)
    {
        var subtask = _subtasks.FirstOrDefault(s => s.Id == subtaskId);
        if (subtask is null) return false;
        subtask.IsDone = isDone;
        Touch();
        return true;
    }

    public bool RemoveSubtask(Guid subtaskId)
    {
        var subtask = _subtasks.FirstOrDefault(s => s.Id == subtaskId);
        if (subtask is null) return false;
        _subtasks.Remove(subtask);
        Touch();
        return true;
    }

    private void Touch() => UpdatedAtUtc = DateTime.UtcNow;
}
