namespace FarmOps.Application.Features.Animals;

/// <summary>
/// The arithmetic behind weight gain and the Eid sale plan, kept apart so it can be tested without a database.
/// Every figure is an estimate from past weighings, and a straight line is assumed.
/// </summary>
public static class FattenPlanner
{
    /// <summary>Weighings closer together than this are too noisy to read a daily gain from.</summary>
    public const int MinimumSpanDays = 7;

    /// <summary>Kilograms gained per day between the first and last weighing, or null when there is not enough to say.</summary>
    public static decimal? DailyGain(IReadOnlyList<(DateOnly Date, decimal Kg)> weighings)
    {
        if (weighings.Count < 2) return null;
        var ordered = weighings.OrderBy(w => w.Date).ToList();
        var days = ordered[^1].Date.DayNumber - ordered[0].Date.DayNumber;
        return days < MinimumSpanDays ? null : decimal.Round((ordered[^1].Kg - ordered[0].Kg) / days, 3);
    }

    /// <summary>Weight on the target day. An animal that is not gaining is not projected to lose weight.</summary>
    public static decimal ProjectedKg(decimal latestKg, DateOnly latestDate, DateOnly target, decimal dailyGain)
    {
        var days = Math.Max(0, target.DayNumber - latestDate.DayNumber);
        return decimal.Round(latestKg + Math.Max(dailyGain, 0m) * days, 1);
    }

    /// <summary>Days from the latest weighing until the animal reaches the weight, or null when it is not gaining.</summary>
    public static int? DaysToWeight(decimal latestKg, decimal wantedKg, decimal dailyGain)
    {
        if (latestKg >= wantedKg) return 0;
        if (dailyGain <= 0) return null;
        return (int)Math.Ceiling((wantedKg - latestKg) / dailyGain);
    }
}
