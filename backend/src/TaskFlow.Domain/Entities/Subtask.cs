using TaskFlow.Domain.Common;

namespace TaskFlow.Domain.Entities;

public sealed class Subtask : Entity
{
    private Subtask() { }

    internal Subtask(Guid taskId, string title)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new ArgumentException("Subtask title is required.", nameof(title));

        TaskItemId = taskId;
        Title = title.Trim();
    }

    public Guid TaskItemId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public bool IsDone { get; internal set; }
}
