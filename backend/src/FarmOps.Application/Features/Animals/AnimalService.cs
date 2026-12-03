using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using FarmOps.Application.Abstractions;
using FarmOps.Application.Common;
using FarmOps.Application.Features.Livestock;
using FarmOps.Application.Features.Reports;
using FarmOps.Domain.Common;
using FarmOps.Domain.Entities;
using FarmOps.Domain.Enums;

namespace FarmOps.Application.Features.Animals;

/// <summary>Create and edit use the same fields. On edit the farm and species are ignored: an animal never moves farm or species.</summary>
public sealed record AnimalRequest(
    Guid? Id,
    [Required] Guid FarmId,
    [EnumDataType(typeof(EnterpriseType))] EnterpriseType Species,
    [Required, StringLength(30, MinimumLength = 1)] string Tag,
    [StringLength(60)] string? Name,
    [EnumDataType(typeof(AnimalSex))] AnimalSex Sex,
    [StringLength(60)] string? Breed,
    DateOnly? BirthDate,
    [EnumDataType(typeof(AnimalPurpose))] AnimalPurpose Purpose,
    Guid? SireId,
    Guid? DamId,
    [StringLength(80)] string? SireText,
    [StringLength(80)] string? DamText,
    DateOnly? AcquiredDate,
    [Range(0, 1_000_000_000)] decimal? PurchasePrice,
    [Range(0, 1_000_000_000)] decimal? TargetPrice,
    Guid? CycleId,
    [StringLength(300)] string? Note);

public sealed record AnimalListItemDto(
    Guid Id, string Tag, string? Name, EnterpriseType Species, AnimalSex Sex, string? Breed, int? AgeMonths, AnimalPurpose Purpose, AnimalStatus Status,
    Guid? CycleId, string? CycleName, decimal? LatestKg, DateOnly? LatestKgDate, decimal? DailyGainKg, decimal? MilkPerDay, DateOnly? ExpectedCalving,
    int? DaysInMilk, string? Sire, string? Dam);

public sealed record AnimalWeightDto(Guid Id, DateOnly Date, decimal Kg, string? Note, string RecordedBy, bool CanDelete);

public sealed record AnimalMilkDayDto(DateOnly Date, decimal? Morning, decimal? Evening, decimal Total);

public sealed record AnimalEventDto(Guid Id, DateOnly Date, AnimalEventKind Kind, string? Detail, string? Method, int? Calves, DateOnly? ExpectedCalving, string? Note, string RecordedBy);

public sealed record AnimalRelativeDto(Guid Id, string Tag, string? Name, AnimalSex Sex, DateOnly? BirthDate, AnimalStatus Status);

/// <summary>Price fields are null for workers.</summary>
public sealed record AnimalDetailDto(
    AnimalListItemDto Summary, DateOnly? BirthDate, DateOnly? AcquiredDate, decimal? PurchasePrice, decimal? TargetPrice,
    DateOnly? ExitDate, decimal? ExitPrice, string? Note, Guid? SireId, Guid? DamId, string? SireText, string? DamText,
    IReadOnlyList<AnimalWeightDto> Weights, IReadOnlyList<AnimalMilkDayDto> Milk, IReadOnlyList<AnimalEventDto> Events,
    IReadOnlyList<AnimalRelativeDto> Offspring, bool CanEdit);

public sealed record WeightRequest(Guid? Id, DateOnly Date, [Range(0.1, 2000)] decimal Kg, [StringLength(200)] string? Note);

public sealed record MilkRequest(Guid? Id, DateOnly Date, [EnumDataType(typeof(MilkSession))] MilkSession Session, [Range(0.01, 100)] decimal Litres);

public sealed record MilkBatchItem(Guid AnimalId, [Range(0, 100)] decimal? Litres);

public sealed record MilkBatchRequest(
    [Required] Guid FarmId, DateOnly Date, [EnumDataType(typeof(MilkSession))] MilkSession Session, [Required] IReadOnlyList<MilkBatchItem> Entries);

public sealed record MilkSheetRowDto(Guid AnimalId, string Tag, string? Name, decimal? Morning, decimal? Evening, decimal? AverageLastWeek);

public sealed record CalfRequest(Guid? Id, [Required, StringLength(30, MinimumLength = 1)] string Tag, [EnumDataType(typeof(AnimalSex))] AnimalSex Sex, [Range(0.1, 200)] decimal? BirthKg);

public sealed record AnimalEventRequest(
    Guid? Id, DateOnly Date, [EnumDataType(typeof(AnimalEventKind))] AnimalEventKind Kind,
    [StringLength(100)] string? Detail, [StringLength(30)] string? Method, [StringLength(300)] string? Note,
    [Range(1, 4)] int? CalfCount, IReadOnlyList<CalfRequest>? Calves);

public sealed record AnimalExitRequest(
    Guid? Id, [EnumDataType(typeof(AnimalStatus))] AnimalStatus Status, DateOnly Date,
    [StringLength(120)] string? Buyer, [Range(0, 1_000_000_000)] decimal? Price, [Range(0, 1_000_000_000)] decimal? AmountReceived);

public sealed record EidPlanRowDto(
    Guid AnimalId, string Tag, string? Name, EnterpriseType Species, string? CycleName,
    decimal? LatestKg, DateOnly? LatestKgDate, int? DaysSinceWeighed, decimal? DailyGainKg, bool GainAssumed,
    decimal? ProjectedKg, int? DaysToWantedKg, decimal? ExpectedPrice, string? PriceBasis,
    decimal? CostSoFar, decimal? ExtraCost, decimal? ProjectedProfit, string Flag);

public sealed record EidPlanDto(
    Guid FarmId, DateOnly TargetDate, int DaysToTarget, int Animals, int Counted, decimal ExpectedTotal, decimal CostTotal, decimal ProfitTotal,
    int NeedWeighing, IReadOnlyList<EidPlanRowDto> Rows);

public interface IAnimalService
{
    Task<Result<IReadOnlyList<AnimalListItemDto>>> ListAsync(Guid farmId, AnimalStatus? status, CancellationToken ct);
    Task<Result<AnimalDetailDto>> GetAsync(Guid id, CancellationToken ct);
    Task<Result<AnimalListItemDto>> CreateAsync(AnimalRequest request, CancellationToken ct);
    Task<Result<AnimalListItemDto>> UpdateAsync(Guid id, AnimalRequest request, CancellationToken ct);
    Task<Result<AnimalWeightDto>> AddWeightAsync(Guid animalId, WeightRequest request, CancellationToken ct);
    Task<Result> DeleteWeightAsync(Guid id, CancellationToken ct);
    Task<Result> AddMilkAsync(Guid animalId, MilkRequest request, CancellationToken ct);
    Task<Result<int>> AddMilkBatchAsync(MilkBatchRequest request, CancellationToken ct);
    Task<Result<IReadOnlyList<MilkSheetRowDto>>> MilkSheetAsync(Guid farmId, DateOnly? date, CancellationToken ct);
    Task<Result<AnimalEventDto>> AddEventAsync(Guid animalId, AnimalEventRequest request, CancellationToken ct);
    Task<Result<AnimalListItemDto>> ExitAsync(Guid animalId, AnimalExitRequest request, CancellationToken ct);
    Task<Result<EidPlanDto>> EidPlanAsync(Guid farmId, DateOnly targetDate, decimal? pricePerKg, decimal? assumedDailyGainKg, decimal? wantedKg, CancellationToken ct);
}

public sealed partial class AnimalService(IAppDbContext db, ICurrentUser currentUser, IClock clock, ILivestockService livestock) : IAnimalService
{
    private const int WeighBackdateDays = 365;
    private const int MilkBackdateDays = 60;
    private const int WeighedAgainAfterDays = 30;
    private const string StockingCategory = "Seed";

    private bool IsFinance => currentUser.Role is UserRole.Owner or UserRole.Manager;

    public async Task<Result<IReadOnlyList<AnimalListItemDto>>> ListAsync(Guid farmId, AnimalStatus? status, CancellationToken ct)
    {
        if (!await db.Farms.AnyAsync(f => f.Id == farmId, ct)) return Errors.NotFound("Farm not found.");
        var q = db.Animals.AsNoTracking().Where(a => a.FarmId == farmId);
        if (status is { } s) q = q.Where(a => a.Status == s);
        var animals = await q.OrderBy(a => a.Tag).ToListAsync(ct);
        return Result<IReadOnlyList<AnimalListItemDto>>.Success(await SummariesAsync(farmId, animals, ct));
    }

    public async Task<Result<AnimalDetailDto>> GetAsync(Guid id, CancellationToken ct)
    {
        var animal = await db.Animals.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, ct);
        if (animal is null) return Errors.NotFound("Animal not found.");

        var summary = (await SummariesAsync(animal.FarmId, [animal], ct))[0];
        var weights = await db.AnimalWeights.AsNoTracking().Where(w => w.AnimalId == id).OrderByDescending(w => w.WeighDate).ThenByDescending(w => w.CreatedAtUtc).Take(100).ToListAsync(ct);
        var since = clock.Today.AddDays(-60);
        var milk = await db.AnimalMilks.AsNoTracking().Where(m => m.AnimalId == id && m.MilkDate >= since).ToListAsync(ct);
        var events = await db.AnimalEvents.AsNoTracking().Where(e => e.AnimalId == id).OrderByDescending(e => e.EventDate).ThenByDescending(e => e.CreatedAtUtc).ToListAsync(ct);
        var kids = await db.Animals.AsNoTracking().Where(a => a.SireId == id || a.DamId == id).OrderByDescending(a => a.BirthDate).ToListAsync(ct);
        var weekAgo = clock.Today.AddDays(-7);

        var milkDays = milk.GroupBy(m => m.MilkDate).OrderByDescending(g => g.Key)
            .Select(g => new AnimalMilkDayDto(g.Key,
                g.FirstOrDefault(x => x.Session == MilkSession.Morning)?.Litres, g.FirstOrDefault(x => x.Session == MilkSession.Evening)?.Litres, g.Sum(x => x.Litres)))
            .ToList();

        return Result<AnimalDetailDto>.Success(new AnimalDetailDto(
            summary, animal.BirthDate, animal.AcquiredDate, IsFinance ? animal.PurchasePrice : null, IsFinance ? animal.TargetPrice : null,
            animal.ExitDate, IsFinance ? animal.ExitPrice : null, animal.Note, animal.SireId, animal.DamId, animal.SireText, animal.DamText,
            weights.Select(w => new AnimalWeightDto(w.Id, w.WeighDate, w.Kg, w.Note, w.RecordedByName, IsFinance && w.WeighDate >= weekAgo)).ToList(),
            milkDays,
            events.Select(e => new AnimalEventDto(e.Id, e.EventDate, e.Kind, e.Detail, e.Method, e.Calves, e.ExpectedCalving, e.Note, e.RecordedByName)).ToList(),
            kids.Select(k => new AnimalRelativeDto(k.Id, k.Tag, k.Name, k.Sex, k.BirthDate, k.Status)).ToList(),
            IsFinance));
    }

    public async Task<Result<AnimalListItemDto>> CreateAsync(AnimalRequest r, CancellationToken ct)
    {
        if (r.Id is { } existingId)
        {
            var existing = await db.Animals.AsNoTracking().FirstOrDefaultAsync(a => a.Id == existingId, ct);
            if (existing is not null) return Result<AnimalListItemDto>.Success((await SummariesAsync(existing.FarmId, [existing], ct))[0]);
            if (await db.ExistsInAnyTenantAsync<Animal>(existingId, ct)) return Errors.Conflict("This id is already in use.");
        }
        if (!await db.Farms.AnyAsync(f => f.Id == r.FarmId, ct)) return Errors.NotFound("Farm not found.");
        if (await CheckProfileAsync(r, r.FarmId, r.Species, null, ct) is { } error) return error;

        Animal animal;
        try
        {
            animal = new Animal(currentUser.TenantId, r.Id, r.FarmId, r.Species, ToProfile(r));
        }
        catch (DomainException ex)
        {
            return Errors.Validation(ex.Message);
        }
        db.Animals.Add(animal);
        await db.SaveChangesAsync(ct);
        return Result<AnimalListItemDto>.Success((await SummariesAsync(animal.FarmId, [animal], ct))[0]);
    }

    public async Task<Result<AnimalListItemDto>> UpdateAsync(Guid id, AnimalRequest r, CancellationToken ct)
    {
        if (!IsFinance) return Errors.Rule("Only the owner or a manager can change an animal's details.");
        var animal = await db.Animals.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (animal is null) return Errors.NotFound("Animal not found.");
        if (await CheckProfileAsync(r, animal.FarmId, animal.Species, animal.Id, ct) is { } error) return error;
        try
        {
            animal.Update(ToProfile(r));
        }
        catch (DomainException ex)
        {
            return Errors.Validation(ex.Message);
        }
        await db.SaveChangesAsync(ct);
        return Result<AnimalListItemDto>.Success((await SummariesAsync(animal.FarmId, [animal], ct))[0]);
    }

    public async Task<Result<AnimalWeightDto>> AddWeightAsync(Guid animalId, WeightRequest r, CancellationToken ct)
    {
        if (r.Id is { } id)
        {
            var existing = await db.AnimalWeights.AsNoTracking().FirstOrDefaultAsync(w => w.Id == id, ct);
            if (existing is not null) return Result<AnimalWeightDto>.Success(ToDto(existing));
            if (await db.ExistsInAnyTenantAsync<AnimalWeight>(id, ct)) return Errors.Conflict("This id is already in use.");
        }
        var animal = await db.Animals.AsNoTracking().FirstOrDefaultAsync(a => a.Id == animalId, ct);
        if (animal is null) return Errors.NotFound("Animal not found.");
        if (animal.Status != AnimalStatus.Active) return Errors.Rule("This animal has left the farm.");
        if (DateError(r.Date, WeighBackdateDays, animal.BirthDate) is { } dateError) return dateError;

        try
        {
            var weight = new AnimalWeight(currentUser.TenantId, r.Id, animalId, r.Date, r.Kg, r.Note, currentUser.UserId, await UserNameAsync(ct));
            db.AnimalWeights.Add(weight);
            await db.SaveChangesAsync(ct);
            return Result<AnimalWeightDto>.Success(ToDto(weight));
        }
        catch (DomainException ex)
        {
            return Errors.Validation(ex.Message);
        }
    }

    public async Task<Result> DeleteWeightAsync(Guid id, CancellationToken ct)
    {
        if (!IsFinance) return Result.Failure(Errors.Rule("Only the owner or a manager can delete a weighing."));
        var weight = await db.AnimalWeights.FirstOrDefaultAsync(w => w.Id == id, ct);
        if (weight is null) return Result.Failure(Errors.NotFound("Weighing not found."));
        if (weight.WeighDate < clock.Today.AddDays(-7)) return Result.Failure(Errors.Rule("Only weighings from the last 7 days can be deleted."));
        db.AnimalWeights.Remove(weight);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result> AddMilkAsync(Guid animalId, MilkRequest r, CancellationToken ct)
    {
        if (r.Id is { } id)
        {
            if (await db.AnimalMilks.AnyAsync(m => m.Id == id, ct)) return Result.Success();
            if (await db.ExistsInAnyTenantAsync<AnimalMilk>(id, ct)) return Result.Failure(Errors.Conflict("This id is already in use."));
        }
        var animal = await db.Animals.AsNoTracking().FirstOrDefaultAsync(a => a.Id == animalId, ct);
        if (animal is null) return Result.Failure(Errors.NotFound("Animal not found."));
        if (MilkError(animal, r.Date) is { } error) return Result.Failure(error);

        try
        {
            await UpsertMilkAsync(animalId, r.Date, r.Session, r.Litres, r.Id, ct);
            await db.SaveChangesAsync(ct);
            return Result.Success();
        }
        catch (DomainException ex)
        {
            return Result.Failure(Errors.Validation(ex.Message));
        }
    }

    public async Task<Result<int>> AddMilkBatchAsync(MilkBatchRequest r, CancellationToken ct)
    {
        if (!await db.Farms.AnyAsync(f => f.Id == r.FarmId, ct)) return Errors.NotFound("Farm not found.");
        var entries = r.Entries.Where(e => e.Litres is > 0).ToList();
        if (entries.Count == 0) return Errors.Validation("Enter the litres for at least one animal.");
        if (entries.Select(e => e.AnimalId).Distinct().Count() != entries.Count) return Errors.Validation("An animal appears twice.");

        var ids = entries.Select(e => e.AnimalId).ToList();
        var animals = await db.Animals.AsNoTracking().Where(a => a.FarmId == r.FarmId && ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
        try
        {
            foreach (var e in entries)
            {
                if (!animals.TryGetValue(e.AnimalId, out var animal)) return Errors.NotFound("Animal not found.");
                if (MilkError(animal, r.Date) is { } error) return error;
                await UpsertMilkAsync(e.AnimalId, r.Date, r.Session, e.Litres!.Value, null, ct);
            }
            await db.SaveChangesAsync(ct);
            return Result<int>.Success(entries.Count);
        }
        catch (DomainException ex)
        {
            return Errors.Validation(ex.Message);
        }
    }

    public async Task<Result<IReadOnlyList<MilkSheetRowDto>>> MilkSheetAsync(Guid farmId, DateOnly? date, CancellationToken ct)
    {
        if (!await db.Farms.AnyAsync(f => f.Id == farmId, ct)) return Errors.NotFound("Farm not found.");
        var day = date ?? clock.Today;
        var weekStart = day.AddDays(-6);
        var cows = await db.Animals.AsNoTracking().Where(a => a.FarmId == farmId && a.Status == AnimalStatus.Active && a.Sex == AnimalSex.Female).ToListAsync(ct);
        var ids = cows.Select(a => a.Id).ToList();
        var recent = await db.AnimalMilks.AsNoTracking().Where(m => ids.Contains(m.AnimalId) && m.MilkDate >= weekStart && m.MilkDate <= day).ToListAsync(ct);

        var rows = cows
            .Where(a => a.Purpose == AnimalPurpose.Dairy || recent.Any(m => m.AnimalId == a.Id))
            .OrderBy(a => a.Tag)
            .Select(a =>
            {
                var mine = recent.Where(m => m.AnimalId == a.Id).ToList();
                var perDay = mine.GroupBy(m => m.MilkDate).Select(g => g.Sum(m => m.Litres)).ToList();
                return new MilkSheetRowDto(a.Id, a.Tag, a.Name,
                    mine.FirstOrDefault(m => m.MilkDate == day && m.Session == MilkSession.Morning)?.Litres,
                    mine.FirstOrDefault(m => m.MilkDate == day && m.Session == MilkSession.Evening)?.Litres,
                    perDay.Count == 0 ? null : decimal.Round(perDay.Average(), 1));
            }).ToList();
        return Result<IReadOnlyList<MilkSheetRowDto>>.Success(rows);
    }

    public async Task<Result<AnimalEventDto>> AddEventAsync(Guid animalId, AnimalEventRequest r, CancellationToken ct)
    {
        if (r.Id is { } id)
        {
            var existing = await db.AnimalEvents.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct);
            if (existing is not null) return Result<AnimalEventDto>.Success(ToDto(existing));
            if (await db.ExistsInAnyTenantAsync<AnimalEvent>(id, ct)) return Errors.Conflict("This id is already in use.");
        }
        var animal = await db.Animals.AsNoTracking().FirstOrDefaultAsync(a => a.Id == animalId, ct);
        if (animal is null) return Errors.NotFound("Animal not found.");
        if (animal.Status != AnimalStatus.Active) return Errors.Rule("This animal has left the farm.");
        if (r.Kind != AnimalEventKind.Note && animal.Sex != AnimalSex.Female) return Errors.Rule("Breeding and calving are recorded on the mother.");
        if (DateError(r.Date, WeighBackdateDays, animal.BirthDate) is { } dateError) return dateError;

        var calves = r.Calves ?? [];
        if (r.Kind != AnimalEventKind.Calving && (calves.Count > 0 || r.CalfCount is not null)) return Errors.Validation("Calves only apply when recording a calving.");
        if (calves.Count > 4) return Errors.Validation("At most 4 calves can be recorded at once.");
        var calfCount = r.Kind == AnimalEventKind.Calving ? r.CalfCount ?? (calves.Count > 0 ? calves.Count : null) : null;
        if (calves.Count > 0 && calfCount != calves.Count) return Errors.Validation("The number of calves does not match the details given.");

        var author = await UserNameAsync(ct);
        DateOnly? expected = r.Kind == AnimalEventKind.Breeding ? r.Date.AddDays(Gestation.Days(animal.Species)) : null;

        string? sireDetail = null;
        if (calves.Count > 0)
        {
            var tags = calves.Select(c => c.Tag.Trim().ToLowerInvariant()).ToList();
            if (tags.Distinct().Count() != tags.Count) return Errors.Validation("Each calf needs its own tag.");
            foreach (var c in calves)
            {
                if (await TagTakenAsync(animal.FarmId, c.Tag, null, ct))
                    return Errors.Conflict($"The tag {c.Tag.Trim()} is already used by another animal on this farm.");
                if (c.Id is { } cid && await db.ExistsInAnyTenantAsync<Animal>(cid, ct)) return Errors.Conflict("This id is already in use.");
            }
            sireDetail = (await db.AnimalEvents.AsNoTracking()
                .Where(e => e.AnimalId == animalId && e.Kind == AnimalEventKind.Breeding && e.EventDate <= r.Date)
                .OrderByDescending(e => e.EventDate).FirstOrDefaultAsync(ct))?.Detail;
        }

        AnimalEvent entry;
        var added = new List<object>();
        try
        {
            entry = new AnimalEvent(currentUser.TenantId, r.Id, animalId, r.Date, r.Kind, r.Detail, r.Method, calfCount, expected, r.Note, currentUser.UserId, author);
            db.AnimalEvents.Add(entry);
            added.Add(entry);

            foreach (var c in calves)
            {
                var calf = new Animal(currentUser.TenantId, c.Id, animal.FarmId, animal.Species, new AnimalProfile(
                    c.Tag, null, c.Sex, animal.Breed, r.Date, c.Sex == AnimalSex.Male ? AnimalPurpose.Fattening : AnimalPurpose.Dairy,
                    null, animal.Id, sireDetail, null, r.Date, null, null, animal.CycleId, null));
                db.Animals.Add(calf);
                added.Add(calf);
                if (c.BirthKg is { } kg)
                {
                    var w = new AnimalWeight(currentUser.TenantId, null, calf.Id, r.Date, kg, "Birth weight", currentUser.UserId, author);
                    db.AnimalWeights.Add(w);
                    added.Add(w);
                }
            }
        }
        catch (DomainException ex)
        {
            foreach (var x in added) db.Detach(x);
            return Errors.Validation(ex.Message);
        }

        if (r.Kind == AnimalEventKind.Calving && calfCount is { } n && animal.CycleId is { } cycleId)
        {
            var born = await livestock.CreateAsync(new CreateLivestockEventRequest(entry.Id, cycleId, r.Date, LivestockEventKind.Birth, n, "Calving", null, null, null), ct);
            if (!born.IsSuccess)
            {
                foreach (var x in added) db.Detach(x);
                return born.Error!;
            }
        }
        else
        {
            await db.SaveChangesAsync(ct);
        }
        return Result<AnimalEventDto>.Success(ToDto(entry));
    }

    public async Task<Result<AnimalListItemDto>> ExitAsync(Guid animalId, AnimalExitRequest r, CancellationToken ct)
    {
        var animal = await db.Animals.FirstOrDefaultAsync(a => a.Id == animalId, ct);
        if (animal is null) return Errors.NotFound("Animal not found.");
        if (r.Status is not (AnimalStatus.Sold or AnimalStatus.Dead)) return Errors.Validation("Choose sold or died.");
        if (animal.Status == r.Status && animal.ExitDate == r.Date)
            return Result<AnimalListItemDto>.Success((await SummariesAsync(animal.FarmId, [animal], ct))[0]);
        if (r.Status == AnimalStatus.Dead && (r.Price is not null || r.AmountReceived is not null || !string.IsNullOrWhiteSpace(r.Buyer)))
            return Errors.Validation("A price and buyer only apply when an animal is sold.");
        if (r.Date > clock.Today) return Errors.Validation("The date cannot be in the future.");

        try
        {
            animal.Leave(r.Status, r.Date, r.Price);
        }
        catch (DomainException ex)
        {
            return Errors.Validation(ex.Message);
        }

        if (animal.CycleId is { } cycleId)
        {
            var kind = r.Status == AnimalStatus.Sold ? LivestockEventKind.Sold : LivestockEventKind.Death;
            var note = $"{animal.Tag}";
            var result = await livestock.CreateAsync(new CreateLivestockEventRequest(
                r.Id, cycleId, r.Date, kind, 1, note, r.Status == AnimalStatus.Sold ? r.Buyer : null,
                r.Status == AnimalStatus.Sold ? r.Price : null, r.Status == AnimalStatus.Sold ? r.AmountReceived : null), ct);
            if (!result.IsSuccess)
            {
                db.Detach(animal);
                return result.Error!;
            }
        }
        else
        {
            if (r.Status == AnimalStatus.Sold && (r.AmountReceived ?? 0) > 0)
            {
                db.Detach(animal);
                return Errors.Validation("Link the animal to a batch to record a sale with money received.");
            }
            await db.SaveChangesAsync(ct);
        }
        return Result<AnimalListItemDto>.Success((await SummariesAsync(animal.FarmId, [animal], ct))[0]);
    }

    private async Task UpsertMilkAsync(Guid animalId, DateOnly date, MilkSession session, decimal litres, Guid? id, CancellationToken ct)
    {
        var current = await db.AnimalMilks.FirstOrDefaultAsync(m => m.AnimalId == animalId && m.MilkDate == date && m.Session == session, ct);
        if (current is not null)
        {
            current.SetLitres(litres);
            return;
        }
        db.AnimalMilks.Add(new AnimalMilk(currentUser.TenantId, id, animalId, date, session, litres, currentUser.UserId, await UserNameAsync(ct)));
    }

    private Error? MilkError(Animal animal, DateOnly date)
    {
        if (animal.Status != AnimalStatus.Active) return Errors.Rule($"{animal.Tag} has left the farm.");
        if (animal.Sex != AnimalSex.Female) return Errors.Rule($"{animal.Tag} is not a female.");
        return DateError(date, MilkBackdateDays, animal.BirthDate);
    }

    private Error? DateError(DateOnly date, int backdateDays, DateOnly? notBefore)
    {
        var today = clock.Today;
        if (date > today) return Errors.Validation("The date cannot be in the future.");
        if (date < today.AddDays(-backdateDays)) return Errors.Rule($"Entries can be at most {backdateDays} days old.");
        if (notBefore is { } birth && date < birth) return Errors.Rule("This is dated before the animal was born.");
        return null;
    }

    private async Task<Error?> CheckProfileAsync(AnimalRequest r, Guid farmId, EnterpriseType species, Guid? selfId, CancellationToken ct)
    {
        if (!IsFinance && (r.PurchasePrice is not null || r.TargetPrice is not null))
            return Errors.Rule("Only the owner or a manager can enter prices.");
        if (r.BirthDate > clock.Today) return Errors.Validation("The birth date cannot be in the future.");
        if (await TagTakenAsync(farmId, r.Tag, selfId, ct)) return Errors.Conflict($"The tag {r.Tag.Trim()} is already used by another animal on this farm.");

        if (r.CycleId is { } cycleId)
        {
            var cycle = await db.Cycles.AsNoTracking().FirstOrDefaultAsync(c => c.Id == cycleId && c.FarmId == farmId, ct);
            if (cycle is null) return Errors.Validation("The batch does not belong to this farm.");
            if (cycle.Enterprise != species) return Errors.Validation("The batch is for a different kind of animal.");
            if (cycle.Status != CycleStatus.Active && selfId is null) return Errors.Rule("This batch is closed.");
        }

        foreach (var (parentId, expectedSex, label) in new[] { (r.SireId, AnimalSex.Male, "father"), (r.DamId, AnimalSex.Female, "mother") })
        {
            if (parentId is not { } pid) continue;
            var parent = await db.Animals.AsNoTracking().FirstOrDefaultAsync(a => a.Id == pid && a.FarmId == farmId, ct);
            if (parent is null) return Errors.Validation($"The {label} was not found on this farm.");
            if (parent.Species != species) return Errors.Validation($"The {label} is a different kind of animal.");
            if (parent.Sex != expectedSex) return Errors.Validation($"The {label} must be a {expectedSex.ToString().ToLowerInvariant()}.");
        }
        return null;
    }

    private async Task<bool> TagTakenAsync(Guid farmId, string tag, Guid? selfId, CancellationToken ct)
    {
        var wanted = tag.Trim().ToLowerInvariant();
        var tags = await db.Animals.AsNoTracking().Where(a => a.FarmId == farmId && a.Status == AnimalStatus.Active && a.Id != selfId).Select(a => a.Tag).ToListAsync(ct);
        return tags.Any(t => t.ToLowerInvariant() == wanted);
    }

    private static AnimalProfile ToProfile(AnimalRequest r) => new(
        r.Tag, r.Name, r.Sex, r.Breed, r.BirthDate, r.Purpose, r.SireId, r.DamId, r.SireText, r.DamText,
        r.AcquiredDate, r.PurchasePrice, r.TargetPrice, r.CycleId, r.Note);

    private async Task<string> UserNameAsync(CancellationToken ct) =>
        await db.Users.AsNoTracking().Where(u => u.Id == currentUser.UserId).Select(u => u.DisplayName).FirstOrDefaultAsync(ct) ?? "";

    private AnimalWeightDto ToDto(AnimalWeight w) =>
        new(w.Id, w.WeighDate, w.Kg, w.Note, w.RecordedByName, IsFinance && w.WeighDate >= clock.Today.AddDays(-7));

    private static AnimalEventDto ToDto(AnimalEvent e) =>
        new(e.Id, e.EventDate, e.Kind, e.Detail, e.Method, e.Calves, e.ExpectedCalving, e.Note, e.RecordedByName);
}
