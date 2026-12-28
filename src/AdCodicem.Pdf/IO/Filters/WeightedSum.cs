using System.Numerics;

namespace AdCodicem.Pdf.IO.Filters;

/// <summary>Adds up bytes, each times a weight.</summary>
internal static class WeightedSum
{
    /// <summary>The most products of a byte and a 16-bit weight that fit in 32 bits together.</summary>
    private const int ProductsPerSum = 257;

    /// <summary>Gives the sum of each byte of <paramref name="values"/> times the weight at its place in <paramref name="weights"/>, as many.</summary>
    public static long Of(ReadOnlySpan<byte> values, ReadOnlySpan<ushort> weights)
    {
        weights = weights[..values.Length];
        long total = 0;
        var i = 0;

        while (i <= values.Length - Vector<byte>.Count)
        {
            var sums = Vector<uint>.Zero;

            // Each turn adds four products to each of the sums.
            for (var turn = 0; turn < ProductsPerSum / 4 && i <= values.Length - Vector<byte>.Count; turn++, i += Vector<byte>.Count)
            {
                Vector.Widen(new Vector<byte>(values[i..]), out var low, out var high);
                sums += Products(low, new Vector<ushort>(weights[i..]));
                sums += Products(high, new Vector<ushort>(weights[(i + Vector<ushort>.Count)..]));
            }

            Vector.Widen(sums, out var lowSums, out var highSums);
            total += (long)Vector.Sum(lowSums + highSums);
        }

        for (; i < values.Length; i++)
        {
            total += (long)values[i] * weights[i];
        }

        return total;
    }

    private static Vector<uint> Products(Vector<ushort> values, Vector<ushort> weights)
    {
        Vector.Widen(values, out var lowValues, out var highValues);
        Vector.Widen(weights, out var lowWeights, out var highWeights);
        return (lowValues * lowWeights) + (highValues * highWeights);
    }
}
