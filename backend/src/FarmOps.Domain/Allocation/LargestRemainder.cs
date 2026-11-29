using System.Numerics;

namespace FarmOps.Domain.Allocation;

/// <summary>
/// Splits an integer amount in proportion to weights so the parts always sum exactly to the total.
/// Uses exact integer arithmetic; leftover units go to the largest fractional parts, ties broken by key order.
/// </summary>
public static class LargestRemainder
{
    public static long[] Distribute(long total, IReadOnlyList<decimal> weights, IReadOnlyList<Guid> tieBreak)
    {
        if (total < 0) throw new ArgumentOutOfRangeException(nameof(total));
        if (weights.Count == 0) return [];
        if (weights.Count != tieBreak.Count) throw new ArgumentException("Weights and keys must match.");
        if (weights.Any(w => w <= 0)) throw new ArgumentException("Weights must be positive.");

        var scale = weights.Max(ScaleOf);
        var factor = 1m;
        for (var i = 0; i < scale; i++) factor *= 10m;
        var integral = weights.Select(w => new BigInteger(decimal.Truncate(w * factor))).ToArray();
        var sum = integral.Aggregate(BigInteger.Zero, (a, b) => a + b);

        var parts = new long[weights.Count];
        var remainders = new BigInteger[weights.Count];
        long assigned = 0;
        for (var i = 0; i < parts.Length; i++)
        {
            var numerator = total * integral[i];
            parts[i] = (long)BigInteger.DivRem(numerator, sum, out remainders[i]);
            assigned += parts[i];
        }

        var leftover = total - assigned;
        var order = Enumerable.Range(0, parts.Length)
            .OrderByDescending(i => remainders[i])
            .ThenBy(i => tieBreak[i])
            .Take((int)leftover);
        foreach (var i in order) parts[i]++;

        return parts;
    }

    private static int ScaleOf(decimal value) => (decimal.GetBits(value)[3] >> 16) & 0xFF;
}
