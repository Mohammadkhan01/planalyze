namespace FarmOps.Application.Abstractions;

public interface IClock
{
    DateTime UtcNow { get; }

    /// <summary>Today's date in the farm's local time zone (entries are dated by farm-local day).</summary>
    DateOnly Today { get; }

    /// <summary>The current date and time on the farm's wall clock.</summary>
    DateTime LocalNow { get; }
}
