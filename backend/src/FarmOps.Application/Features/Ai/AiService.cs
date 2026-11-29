using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using FarmOps.Application.Abstractions;
using FarmOps.Application.Common;
using FarmOps.Domain.Common;
using FarmOps.Domain.Enums;

namespace FarmOps.Application.Features.Ai;

public interface IAiService
{
    Task<Result<ExpenseDraftDto>> DraftExpenseAsync(ExpenseDraftRequest request, CancellationToken ct);
}

public sealed class AiService(
    IExpenseExtractor extractor,
    IAppDbContext db,
    IClock clock,
    IOptions<ExpenseDraftOptions> options) : IAiService
{
    public async Task<Result<ExpenseDraftDto>> DraftExpenseAsync(ExpenseDraftRequest request, CancellationToken ct)
    {
        var text = request.Text.Trim();
        if (text.Length < 3) return Errors.Validation("Describe the expense in a short sentence.");

        var context = await BuildContextAsync(ct);
        var raw = await extractor.ExtractAsync(text, context, ct);
        return Result<ExpenseDraftDto>.Success(ExpenseDraftValidator.Validate(raw, context, options.Value.MaxExpenseAmount));
    }

    private async Task<ExpenseExtractionContext> BuildContextAsync(CancellationToken ct)
    {
        var farms = await db.Farms.AsNoTracking().Select(f => new ContextFarm(f.Id, f.Name)).ToListAsync(ct);
        var units = await db.Units.AsNoTracking().Where(u => u.ArchivedAtUtc == null)
            .Select(u => new ContextUnit(u.Id, u.FarmId, u.Name, u.Type)).ToListAsync(ct);
        var cycles = await db.Cycles.AsNoTracking().Where(c => c.Status == CycleStatus.Active)
            .Select(c => new ContextCycle(c.Id, c.FarmId, c.UnitId, c.Name, c.Enterprise)).ToListAsync(ct);

        return new ExpenseExtractionContext(clock.Today, farms, units, cycles, ExpenseCategories.All.Select(c => c.Key).ToList());
    }
}
