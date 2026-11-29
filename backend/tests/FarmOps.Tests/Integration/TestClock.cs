namespace FarmOps.Tests.Integration;

/// <summary>The farm day the API sees. The test host pins the time zone, so tests do not depend on the machine's clock zone.</summary>
public static class TestClock
{
    public const string ZoneId = "Asia/Dhaka";

    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById(ZoneId);

    public static DateTime Now => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Zone);

    public static DateOnly Today => DateOnly.FromDateTime(Now);
}
