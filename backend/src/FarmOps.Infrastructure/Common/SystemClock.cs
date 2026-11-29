using FarmOps.Application.Abstractions;

namespace FarmOps.Infrastructure.Common;

internal sealed class SystemClock(TimeZoneInfo farmTimeZone) : IClock
{
    public DateTime UtcNow => DateTime.UtcNow;

    public DateTime LocalNow => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, farmTimeZone);

    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, farmTimeZone));

    public static TimeZoneInfo Resolve(string? id)
    {
        id ??= "Asia/Dhaka";
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            // Bangladesh has no DST, so a fixed offset is exact when the tz database is missing (slim containers).
            return id == "Asia/Dhaka"
                ? TimeZoneInfo.CreateCustomTimeZone("Asia/Dhaka", TimeSpan.FromHours(6), "Bangladesh Standard Time", "BST")
                : TimeZoneInfo.Utc;
        }
    }
}
