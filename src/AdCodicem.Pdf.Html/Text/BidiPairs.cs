namespace AdCodicem.Pdf.Html.Text;

/// <summary>The characters that go in pairs: the brackets that take one direction (UAX #9, BD14 to BD16), and those drawn as their mirror image (L4).</summary>
internal static class BidiPairs
{
    /// <summary>Gives the pair a bracket is of, by the opening one; negative for a closing one, 0 for what is no bracket.</summary>
    /// <param name="codePoint">The character.</param>
    /// <returns>The pair.</returns>
    public static int PairOf(int codePoint) => Find(BidiPairData.Brackets, codePoint);

    /// <summary>Gives the character drawn in the place of another where the text runs from right to left: itself for most.</summary>
    /// <param name="codePoint">The character.</param>
    /// <returns>The other.</returns>
    public static int MirrorOf(int codePoint) => Find(BidiPairData.Mirrors, codePoint) is not 0 and var mirror ? mirror : codePoint;

    private static int Find(ReadOnlySpan<int> rows, int codePoint)
    {
        var (low, high) = (0, (rows.Length / 2) - 1);

        while (low <= high)
        {
            var middle = (low + high) >>> 1;

            if (rows[2 * middle] == codePoint)
            {
                return rows[(2 * middle) + 1];
            }

            (low, high) = codePoint < rows[2 * middle] ? (low, middle - 1) : (middle + 1, high);
        }

        return 0;
    }
}
