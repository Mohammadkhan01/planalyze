using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using FarmOps.Application.Abstractions;
using FarmOps.Application.Common;
using FarmOps.Domain.Entities;

namespace FarmOps.Application.Features.Routine;

public static class TimeText
{
    public const string Pattern = @"^([01]\d|2[0-3]):[0-5]\d$";
    public static bool TryParse(string text, out TimeOnly time) =>
        TimeOnly.TryParseExact(text, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
    public static string Format(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);
}

public sealed record RoutineTaskRequest(
    [Required] Guid FarmId,
    [Required, StringLength(120, MinimumLength = 1)] string Title,
    [Required, RegularExpression(TimeText.Pattern)] string Start,
    [Required, RegularExpression(TimeText.Pattern)] string End);

public sealed record RoutineTaskUpdateRequest(
    [Required, StringLength(120, MinimumLength = 1)] string Title,
    [Required, RegularExpression(TimeText.Pattern)] string Start,
    [Required, RegularExpression(TimeText.Pattern)] string End);

public sealed record CompletionRequest(bool Done);

public sealed record RoutineTaskDto(Guid Id, Guid FarmId, string Title, string Start, string End);

public sealed record RoutineItemDto(Guid TaskId, string Title, string Start, string End, bool Done, string? DoneBy, DateTime? DoneAtUtc);

public sealed record RoutineDayDto(DateOnly Date, int Total, int Done, IReadOnlyList<RoutineItemDto> Items);

public sealed record RoutineHistoryDto(DateOnly Date, int Total, int Done);

public interface IRoutineService
{
    Task<Result<IReadOnlyList<RoutineTaskDto>>> ListTasksAsync(Guid farmId, CancellationToken ct);
    Task<Result<RoutineTaskDto>> CreateTaskAsync(RoutineTaskRequest request, CancellationToken ct);
    Task<Result<RoutineTaskDto>> UpdateTaskAsync(Guid id, RoutineTaskUpdateRequest request, CancellationToken ct);
    Task<Result> RetireTaskAsync(Guid id, CancellationToken ct);
    Task<Result<IReadOnlyList<RoutineTaskDto>>> CreateStarterAsync(Guid farmId, CancellationToken ct);
    Task<Result<RoutineDayDto>> DayAsync(Guid farmId, DateOnly? date, CancellationToken ct);
    Task<Result<RoutineItemDto>> SetCompletionAsync(Guid taskId, DateOnly date, bool done, CancellationToken ct);
    Task<Result<IReadOnlyList<RoutineHistoryDto>>> HistoryAsync(Guid farmId, int days, CancellationToken ct);
}

public sealed class RoutineService(IAppDbContext db, ICurrentUser currentUser, IClock clock) : IRoutineService
{
    private static readonly (string Title, string Start, string End)[] Starter =
    [
        ("Milk the cows (গরুর দুধ দোয়ানো)", "05:00", "06:00"),
        ("Clean the sheds (শেড পরিষ্কার)", "06:00", "08:00"),
        ("Cut grass for the animals (ঘাস কাটা)", "08:00", "09:00"),
        ("Feed animals and poultry (খাবার দেওয়া)", "09:00", "10:00"),
        ("Prune vegetables and trees (সবজি ও গাছ ছাঁটাই)", "10:00", "12:00"),
        ("Check the pond, water and fish feed (পুকুর দেখা)", "12:00", "13:00"),
        ("Collect eggs and vegetables (ডিম ও সবজি সংগ্রহ)", "14:00", "16:00"),
        ("Evening check and lock up (সন্ধ্যার পরিদর্শন)", "17:30", "18:30"),
    ];

    private const int HistoryMaxDays = 31;

    public async Task<Result<IReadOnlyList<RoutineTaskDto>>> ListTasksAsync(Guid farmId, CancellationToken ct)
    {
        if (!await FarmExistsAsync(farmId, ct)) return Errors.NotFound("Farm not found.");
        return Result<IReadOnlyList<RoutineTaskDto>>.Success(await ActiveTasksAsync(farmId, ct));
    }

    public async Task<Result<RoutineTaskDto>> CreateTaskAsync(RoutineTaskRequest r, CancellationToken ct)
    {
        if (!await FarmExistsAsync(r.FarmId, ct)) return Errors.NotFound("Farm not found.");
        if (!TimeText.TryParse(r.Start, out var start) || !TimeText.TryParse(r.End, out var end))
            return Errors.Validation("Times must look like 06:30.");

        var task = new RoutineTask(currentUser.TenantId, r.FarmId, r.Title, start, end);
        db.RoutineTasks.Add(task);
        await db.SaveChangesAsync(ct);
        return Result<RoutineTaskDto>.Success(ToDto(task));
    }

    public async Task<Result<RoutineTaskDto>> UpdateTaskAsync(Guid id, RoutineTaskUpdateRequest r, CancellationToken ct)
    {
        var task = await db.RoutineTasks.FirstOrDefaultAsync(t => t.Id == id && t.IsActive, ct);
        if (task is null) return Errors.NotFound("Task not found.");
        if (!TimeText.TryParse(r.Start, out var start) || !TimeText.TryParse(r.End, out var end))
            return Errors.Validation("Times must look like 06:30.");

        task.Update(r.Title, start, end);
        await db.SaveChangesAsync(ct);
        return Result<RoutineTaskDto>.Success(ToDto(task));
    }

    public async Task<Result> RetireTaskAsync(Guid id, CancellationToken ct)
    {
        var task = await db.RoutineTasks.FirstOrDefaultAsync(t => t.Id == id && t.IsActive, ct);
        if (task is null) return Result.Failure(Errors.NotFound("Task not found."));
        task.Retire();
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<RoutineTaskDto>>> CreateStarterAsync(Guid farmId, CancellationToken ct)
    {
        if (!await FarmExistsAsync(farmId, ct)) return Errors.NotFound("Farm not found.");
        if (await db.RoutineTasks.AnyAsync(t => t.FarmId == farmId && t.IsActive, ct))
            return Errors.Conflict("This farm already has a routine. Edit it instead.");

        foreach (var (title, start, end) in Starter)
        {
            TimeText.TryParse(start, out var s);
            TimeText.TryParse(end, out var e);
            db.RoutineTasks.Add(new RoutineTask(currentUser.TenantId, farmId, title, s, e));
        }
        await db.SaveChangesAsync(ct);
        return Result<IReadOnlyList<RoutineTaskDto>>.Success(await ActiveTasksAsync(farmId, ct));
    }

    public async Task<Result<RoutineDayDto>> DayAsync(Guid farmId, DateOnly? date, CancellationToken ct)
    {
        if (!await FarmExistsAsync(farmId, ct)) return Errors.NotFound("Farm not found.");
        var day = date ?? clock.Today;
        if (day > clock.Today) return Errors.Validation("That day has not happened yet.");

        var tasks = await db.RoutineTasks.AsNoTracking()
            .Where(t => t.FarmId == farmId && t.IsActive).ToListAsync(ct);
        var taskIds = tasks.Select(t => t.Id).ToList();
        var done = await db.RoutineCompletions.AsNoTracking()
            .Where(c => c.Date == day && taskIds.Contains(c.TaskId)).ToListAsync(ct);
        var byTask = done.ToDictionary(c => c.TaskId);

        var items = tasks
            .OrderBy(t => t.StartTime).ThenBy(t => t.Title)
            .Select(t => byTask.TryGetValue(t.Id, out var c)
                ? new RoutineItemDto(t.Id, t.Title, TimeText.Format(t.StartTime), TimeText.Format(t.EndTime), true, c.CompletedByName, c.CompletedAtUtc)
                : new RoutineItemDto(t.Id, t.Title, TimeText.Format(t.StartTime), TimeText.Format(t.EndTime), false, null, null))
            .ToList();
        return Result<RoutineDayDto>.Success(new RoutineDayDto(day, items.Count, items.Count(i => i.Done), items));
    }

    public async Task<Result<RoutineItemDto>> SetCompletionAsync(Guid taskId, DateOnly date, bool done, CancellationToken ct)
    {
        var today = clock.Today;
        if (date > today) return Errors.Validation("A task cannot be ticked for a day that has not happened yet.");
        if (date < today.AddDays(-1)) return Errors.Rule("Only today's and yesterday's routine can be changed.");

        var task = await db.RoutineTasks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == taskId && t.IsActive, ct);
        if (task is null) return Errors.NotFound("Task not found.");

        var existing = await db.RoutineCompletions.FirstOrDefaultAsync(c => c.TaskId == taskId && c.Date == date, ct);
        if (done && existing is null)
        {
            var name = await db.Users.AsNoTracking().Where(u => u.Id == currentUser.UserId).Select(u => u.DisplayName).FirstOrDefaultAsync(ct) ?? "";
            var created = new RoutineCompletion(currentUser.TenantId, taskId, date, currentUser.UserId, name, clock.UtcNow);
            db.RoutineCompletions.Add(created);
            try
            {
                await db.SaveChangesAsync(ct);
                existing = created;
            }
            catch (DbUpdateException)
            {
                // Someone ticked the same task at the same moment; the unique index kept one row, which is what we want.
                db.Detach(created);
                existing = await db.RoutineCompletions.AsNoTracking().FirstOrDefaultAsync(c => c.TaskId == taskId && c.Date == date, ct);
            }
        }
        else if (!done && existing is not null)
        {
            db.RoutineCompletions.Remove(existing);
            await db.SaveChangesAsync(ct);
            existing = null;
        }

        return Result<RoutineItemDto>.Success(new RoutineItemDto(
            task.Id, task.Title, TimeText.Format(task.StartTime), TimeText.Format(task.EndTime),
            existing is not null, existing?.CompletedByName, existing?.CompletedAtUtc));
    }

    public async Task<Result<IReadOnlyList<RoutineHistoryDto>>> HistoryAsync(Guid farmId, int days, CancellationToken ct)
    {
        if (!await FarmExistsAsync(farmId, ct)) return Errors.NotFound("Farm not found.");
        days = Math.Clamp(days, 1, HistoryMaxDays);

        var taskIds = await db.RoutineTasks.AsNoTracking().Where(t => t.FarmId == farmId && t.IsActive).Select(t => t.Id).ToListAsync(ct);
        var from = clock.Today.AddDays(-(days - 1));
        var completions = await db.RoutineCompletions.AsNoTracking()
            .Where(c => c.Date >= from && taskIds.Contains(c.TaskId)).Select(c => c.Date).ToListAsync(ct);
        var perDay = completions.GroupBy(d => d).ToDictionary(g => g.Key, g => g.Count());

        IReadOnlyList<RoutineHistoryDto> rows = Enumerable.Range(0, days)
            .Select(i => from.AddDays(i))
            .Select(d => new RoutineHistoryDto(d, taskIds.Count, perDay.GetValueOrDefault(d)))
            .ToList();
        return Result<IReadOnlyList<RoutineHistoryDto>>.Success(rows);
    }

    private Task<bool> FarmExistsAsync(Guid farmId, CancellationToken ct) => db.Farms.AnyAsync(f => f.Id == farmId, ct);

    private async Task<IReadOnlyList<RoutineTaskDto>> ActiveTasksAsync(Guid farmId, CancellationToken ct)
    {
        var tasks = await db.RoutineTasks.AsNoTracking().Where(t => t.FarmId == farmId && t.IsActive).ToListAsync(ct);
        return tasks.OrderBy(t => t.StartTime).ThenBy(t => t.Title).Select(ToDto).ToList();
    }

    private static RoutineTaskDto ToDto(RoutineTask t) =>
        new(t.Id, t.FarmId, t.Title, TimeText.Format(t.StartTime), TimeText.Format(t.EndTime));
}
