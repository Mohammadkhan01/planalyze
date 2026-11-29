using Microsoft.EntityFrameworkCore;
using TaskFlow.Application.Abstractions;
using TaskFlow.Application.Common;
using TaskFlow.Application.Tasks;
using TaskFlow.Domain.Entities;
using TaskFlow.Domain.Enums;

namespace TaskFlow.Infrastructure.Persistence.Repositories;

internal sealed class TaskRepository(AppDbContext db) : ITaskRepository
{
    public Task<TaskItem?> GetOwnedAsync(Guid ownerId, Guid taskId, CancellationToken ct) =>
        db.Tasks.Include(t => t.Subtasks).FirstOrDefaultAsync(t => t.Id == taskId && t.OwnerId == ownerId, ct);

    public async Task<PagedResult<TaskItem>> SearchAsync(Guid ownerId, TaskQuery query, CancellationToken ct)
    {
        var q = db.Tasks.AsNoTracking().Where(t => t.OwnerId == ownerId);

        if (query.Status is { } status) q = q.Where(t => t.Status == status);
        if (query.Priority is { } priority) q = q.Where(t => t.Priority == priority);
        if (query.Search is { } search)
            q = q.Where(t => t.Title.Contains(search) || (t.Description != null && t.Description.Contains(search)));

        var total = await q.CountAsync(ct);

        var items = await q
            .Include(t => t.Subtasks)
            .OrderBy(t => t.Status == TaskItemStatus.Done)
            .ThenBy(t => t.DueDateUtc == null)
            .ThenBy(t => t.DueDateUtc)
            .ThenByDescending(t => t.CreatedAtUtc)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync(ct);

        return new PagedResult<TaskItem>(items, query.Page, query.PageSize, total);
    }

    public async Task<IReadOnlyDictionary<TaskItemStatus, int>> CountByStatusAsync(Guid ownerId, CancellationToken ct) =>
        await db.Tasks.AsNoTracking()
            .Where(t => t.OwnerId == ownerId)
            .GroupBy(t => t.Status)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

    public Task<int> CountOverdueAsync(Guid ownerId, DateTime nowUtc, CancellationToken ct) =>
        db.Tasks.CountAsync(t => t.OwnerId == ownerId
                                 && t.Status != TaskItemStatus.Done
                                 && t.DueDateUtc != null
                                 && t.DueDateUtc < nowUtc, ct);

    public async Task AddAsync(TaskItem task, CancellationToken ct) => await db.Tasks.AddAsync(task, ct);

    public void Remove(TaskItem task) => db.Tasks.Remove(task);
}
