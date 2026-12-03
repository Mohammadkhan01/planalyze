using FarmOps.Domain.Common;
using FarmOps.Domain.Enums;

namespace FarmOps.Domain.Entities;

/// <summary>What is known about one animal. Replaced as a whole when the owner edits it.</summary>
public sealed record AnimalProfile(
    string Tag, string? Name, AnimalSex Sex, string? Breed, DateOnly? BirthDate, AnimalPurpose Purpose,
    Guid? SireId, Guid? DamId, string? SireText, string? DamText,
    DateOnly? AcquiredDate, decimal? PurchasePrice, decimal? TargetPrice, Guid? CycleId, string? Note);

/// <summary>
/// One cow, bull, goat and so on, kept by its ear tag. The head count of a batch stays in the livestock log; this is the
/// detail behind it: parents, weight over time, milk, breeding and calving.
/// </summary>
public sealed class Animal : TenantEntity
{
    private Animal() : base(Guid.Empty) { }

    public Animal(Guid tenantId, Guid? id, Guid farmId, EnterpriseType species, AnimalProfile profile) : base(tenantId)
    {
        if (id is { } given) Id = given;
        if (species is not (EnterpriseType.Cattle or EnterpriseType.Goat))
            throw new DomainException("Individual records are kept for cattle and goats.");
        FarmId = farmId;
        Species = species;
        Update(profile);
    }

    public Guid FarmId { get; private set; }
    public EnterpriseType Species { get; private set; }
    public string Tag { get; private set; } = string.Empty;
    public string? Name { get; private set; }
    public AnimalSex Sex { get; private set; }
    public string? Breed { get; private set; }
    public DateOnly? BirthDate { get; private set; }
    public AnimalPurpose Purpose { get; private set; }

    public Guid? SireId { get; private set; }
    public Guid? DamId { get; private set; }

    /// <summary>For parents that are not in the herd, such as a bull or an AI straw.</summary>
    public string? SireText { get; private set; }
    public string? DamText { get; private set; }

    public DateOnly? AcquiredDate { get; private set; }
    public decimal? PurchasePrice { get; private set; }

    /// <summary>What the owner hopes to get for it. Used by the Eid sale planner instead of a price per kg.</summary>
    public decimal? TargetPrice { get; private set; }

    /// <summary>The batch whose feed and care costs this animal shares.</summary>
    public Guid? CycleId { get; private set; }
    public string? Note { get; private set; }

    public AnimalStatus Status { get; private set; } = AnimalStatus.Active;
    public DateOnly? ExitDate { get; private set; }
    public decimal? ExitPrice { get; private set; }

    public void Update(AnimalProfile p)
    {
        if (string.IsNullOrWhiteSpace(p.Tag)) throw new DomainException("An ear tag or number is required.");
        if (p.Tag.Trim().Length > 30) throw new DomainException("The tag can have at most 30 characters.");
        if (p.SireId == Id || p.DamId == Id) throw new DomainException("An animal cannot be its own parent.");
        if (p.PurchasePrice is < 0 || p.TargetPrice is < 0) throw new DomainException("A price cannot be negative.");
        if ((p.PurchasePrice is { } a && !Money.HasValidScale(a)) || (p.TargetPrice is { } b && !Money.HasValidScale(b)))
            throw new DomainException("Money values can have at most 2 decimal places.");
        if (p.BirthDate is { } birth && p.AcquiredDate is { } got && got < birth)
            throw new DomainException("It cannot be acquired before it was born.");

        Tag = p.Tag.Trim();
        Name = Clean(p.Name);
        Sex = p.Sex;
        Breed = Clean(p.Breed);
        BirthDate = p.BirthDate;
        Purpose = p.Purpose;
        SireId = p.SireId;
        DamId = p.DamId;
        SireText = p.SireId is null ? Clean(p.SireText) : null;
        DamText = p.DamId is null ? Clean(p.DamText) : null;
        AcquiredDate = p.AcquiredDate;
        PurchasePrice = p.PurchasePrice;
        TargetPrice = p.TargetPrice;
        CycleId = p.CycleId;
        Note = Clean(p.Note);
    }

    public void Leave(AnimalStatus status, DateOnly date, decimal? price)
    {
        if (Status != AnimalStatus.Active) throw new DomainException("This animal has already left the farm.");
        if (status == AnimalStatus.Active) throw new DomainException("Choose sold or died.");
        if (BirthDate is { } birth && date < birth) throw new DomainException("The date is before the animal was born.");
        if (price is < 0) throw new DomainException("A price cannot be negative.");
        Status = status;
        ExitDate = date;
        ExitPrice = status == AnimalStatus.Sold ? price : null;
    }

    private static string? Clean(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
}

/// <summary>One weighing. Fattening is judged by how fast the weight rises between weighings.</summary>
public sealed class AnimalWeight : TenantEntity
{
    private AnimalWeight() : base(Guid.Empty) { }

    public AnimalWeight(Guid tenantId, Guid? id, Guid animalId, DateOnly date, decimal kg, string? note, Guid recordedByUserId, string recordedByName)
        : base(tenantId)
    {
        if (id is { } given) Id = given;
        if (kg <= 0 || kg > 2000) throw new DomainException("Weight must be between 0 and 2000 kg.");
        if (decimal.Round(kg, 2) != kg) throw new DomainException("Weight can have at most 2 decimal places.");
        AnimalId = animalId;
        WeighDate = date;
        Kg = kg;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        RecordedByUserId = recordedByUserId;
        RecordedByName = recordedByName;
    }

    public Guid AnimalId { get; private set; }
    public DateOnly WeighDate { get; private set; }
    public decimal Kg { get; private set; }
    public string? Note { get; private set; }
    public Guid RecordedByUserId { get; private set; }
    public string RecordedByName { get; private set; } = string.Empty;
}

/// <summary>Milk from one animal for one milking. A second entry for the same milking replaces the first.</summary>
public sealed class AnimalMilk : TenantEntity
{
    private AnimalMilk() : base(Guid.Empty) { }

    public AnimalMilk(Guid tenantId, Guid? id, Guid animalId, DateOnly date, MilkSession session, decimal litres, Guid recordedByUserId, string recordedByName)
        : base(tenantId)
    {
        if (id is { } given) Id = given;
        AnimalId = animalId;
        MilkDate = date;
        Session = session;
        RecordedByUserId = recordedByUserId;
        RecordedByName = recordedByName;
        SetLitres(litres);
    }

    public Guid AnimalId { get; private set; }
    public DateOnly MilkDate { get; private set; }
    public MilkSession Session { get; private set; }
    public decimal Litres { get; private set; }
    public Guid RecordedByUserId { get; private set; }
    public string RecordedByName { get; private set; } = string.Empty;

    public void SetLitres(decimal litres)
    {
        if (litres <= 0 || litres > 100) throw new DomainException("Milk must be between 0 and 100 litres for one milking.");
        if (decimal.Round(litres, 2) != litres) throw new DomainException("Milk can have at most 2 decimal places.");
        Litres = litres;
    }
}

/// <summary>Breeding, calving or a note about one animal. Append-only.</summary>
public sealed class AnimalEvent : TenantEntity
{
    private AnimalEvent() : base(Guid.Empty) { }

    public AnimalEvent(
        Guid tenantId, Guid? id, Guid animalId, DateOnly date, AnimalEventKind kind, string? detail, string? method, int? calves,
        DateOnly? expectedCalving, string? note, Guid recordedByUserId, string recordedByName) : base(tenantId)
    {
        if (id is { } given) Id = given;
        if (calves is < 1 or > 4) throw new DomainException("Calves must be between 1 and 4.");
        AnimalId = animalId;
        EventDate = date;
        Kind = kind;
        Detail = string.IsNullOrWhiteSpace(detail) ? null : detail.Trim();
        Method = string.IsNullOrWhiteSpace(method) ? null : method.Trim();
        Calves = kind == AnimalEventKind.Calving ? calves : null;
        ExpectedCalving = kind == AnimalEventKind.Breeding ? expectedCalving : null;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        RecordedByUserId = recordedByUserId;
        RecordedByName = recordedByName;
    }

    public Guid AnimalId { get; private set; }
    public DateOnly EventDate { get; private set; }
    public AnimalEventKind Kind { get; private set; }

    /// <summary>For breeding, the bull or straw used.</summary>
    public string? Detail { get; private set; }

    /// <summary>For breeding: artificial insemination or natural service.</summary>
    public string? Method { get; private set; }
    public int? Calves { get; private set; }
    public DateOnly? ExpectedCalving { get; private set; }
    public string? Note { get; private set; }
    public Guid RecordedByUserId { get; private set; }
    public string RecordedByName { get; private set; } = string.Empty;
}

/// <summary>How long each species carries a calf or kid. A planning aid, not a promise.</summary>
public static class Gestation
{
    public static int Days(EnterpriseType species) => species == EnterpriseType.Goat ? 150 : 283;
}
