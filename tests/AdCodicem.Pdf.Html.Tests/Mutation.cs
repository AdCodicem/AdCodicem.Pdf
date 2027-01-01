namespace AdCodicem.Pdf.Html.Tests;

/// <summary>Breaks a document in a few places, the same for the same seed: what the fuzzing targets of this suite read.</summary>
internal static class Mutation
{
    /// <summary>How long a mutant may be made by repeating a part of it.</summary>
    private const int Longest = 1 << 20;

    /// <summary>Gives a mutant.</summary>
    /// <param name="original">What it is of.</param>
    /// <param name="breaks">What its language gives a meaning to, put where it does not belong.</param>
    /// <param name="random">What decides of it.</param>
    /// <param name="repeats">Whether a part may be repeated hundreds of times, which finds what costs more than its length.</param>
    internal static byte[] Of(byte[] original, byte[][] breaks, Random random, bool repeats = false)
    {
        var mutant = new List<byte>(original);

        for (var changes = random.Next(1, 9); changes > 0 && mutant.Count > 0; changes--)
        {
            var at = random.Next(mutant.Count);
            var length = Math.Min(random.Next(1, 64), mutant.Count - at);

            switch (random.Next(repeats ? 6 : 5))
            {
                case 0:
                    mutant[at] = (byte)random.Next(256);
                    break;
                case 1:
                    mutant.RemoveRange(at, length);
                    break;
                case 2:
                    mutant.InsertRange(at, breaks[random.Next(breaks.Length)]);
                    break;
                case 3:
                    mutant.InsertRange(random.Next(mutant.Count), mutant.GetRange(at, length));
                    break;
                case 4:
                    mutant.RemoveRange(at, mutant.Count - at);
                    break;
                default:
                    var times = Math.Min(random.Next(2, 1_000), (Longest - mutant.Count) / length);
                    mutant.InsertRange(at, Enumerable.Repeat(mutant.GetRange(at, length), Math.Max(times, 0)).SelectMany(part => part));
                    break;
            }
        }

        return [.. mutant];
    }
}
