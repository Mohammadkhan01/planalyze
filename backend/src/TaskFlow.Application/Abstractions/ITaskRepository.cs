using TaskFlow.Application.Common;
using TaskFlow.Application.Tasks;
using TaskFlow.Domain.Entities;
using TaskFlow.Domain.Enums;

namespace TaskFlow.Application.Abstractions;

public interface ITaskRepository
{
    Task<TaskItem?> GetOwnedAsync(Guid ownerId, Guid taskId, CancellationToken ct);
    Task<PagedResult<TaskItem>> SearchAsync(Guid ownerId, TaskQuery query, CancellationToken ct);
    Task<IReadOnlyDictionary<TaskItemStatus, int>> CountByStatusAsync(Guid ownerId, CancellationToken ct);
    Task<int> CountOverdueAsync(Guid ownerId, DateTime nowUtc, CancellationToken ct);
    Task AddAsync(TaskItem task, CancellationToken ct);
    void Remove(TaskItem task);
}
