namespace FarmOps.Domain.Common;

public static class Money
{
    public const int Scale = 2;

    public static bool HasValidScale(decimal amount) => decimal.Round(amount, Scale) == amount;

    /// <summary>Converts a 2-decimal amount to integer minor units (paisa/cents) exactly.</summary>
    public static long ToMinor(decimal amount) => (long)decimal.Round(amount * 100m, 0, MidpointRounding.AwayFromZero);

    public static decimal FromMinor(long minor) => minor / 100m;
}
