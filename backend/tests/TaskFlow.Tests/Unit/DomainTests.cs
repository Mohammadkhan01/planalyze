using TaskFlow.Domain.Entities;
using TaskFlow.Domain.Enums;

namespace TaskFlow.Tests.Unit;

public sealed class DomainTests
{
    [Fact]
    public void Task_requires_title()
    {
        Assert.Throws<ArgumentException>(() => new TaskItem(Guid.NewGuid(), "  ", null, TaskPriority.Low, null));
    }

    [Fact]
    public void Task_trims_and_normalises_input()
    {
        var task = new TaskItem(Guid.NewGuid(), "  Hello  ", "   ", TaskPriority.Low, null);
        Assert.Equal("Hello", task.Title);
        Assert.Null(task.Description);
    }

    [Fact]
    public void Subtask_operations_report_missing_ids()
    {
        var task = new TaskItem(Guid.NewGuid(), "Hello", null, TaskPriority.Low, null);
        var sub = task.AddSubtask("Step");

        Assert.True(task.ToggleSubtask(sub.Id, true));
        Assert.True(sub.IsDone);
        Assert.False(task.ToggleSubtask(Guid.NewGuid(), true));
        Assert.True(task.RemoveSubtask(sub.Id));
        Assert.False(task.RemoveSubtask(sub.Id));
    }

    [Fact]
    public void User_email_is_normalised()
    {
        var user = new User("  Ada@Example.COM ", "Ada", "hash");
        Assert.Equal("ada@example.com", user.Email);
    }
}
