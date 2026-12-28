namespace AdCodicem.Pdf.Fonts;

/// <summary>The Unicode code points a face has a glyph for, as its <c>cmap</c> table maps them.</summary>
public sealed class PdfFontCoverage
{
    private readonly PdfCodePointRange[] _ranges;

    /// <summary>Initializes the coverage of <paramref name="ranges"/>, sorted, apart from each other, and the instance's own from now on.</summary>
    internal PdfFontCoverage(PdfCodePointRange[] ranges)
    {
        _ranges = ranges;
        Ranges = Array.AsReadOnly(ranges);

        foreach (var range in ranges)
        {
            Count += range.Last - range.First + 1;
        }
    }

    /// <summary>Gets the runs of code points covered, in order, none touching the next.</summary>
    public IReadOnlyList<PdfCodePointRange> Ranges { get; }

    /// <summary>Gets how many code points are covered.</summary>
    public int Count { get; }

    /// <summary>Tells whether the face has a glyph for <paramref name="codePoint"/>. It allocates nothing.</summary>
    /// <param name="codePoint">The code point; any other number is covered by no face.</param>
    /// <returns>Whether the face maps it to a glyph other than <c>.notdef</c>.</returns>
    public bool Covers(int codePoint)
    {
        var (low, high) = (0, _ranges.Length - 1);

        while (low <= high)
        {
            var middle = (low + high) >>> 1;
            var range = _ranges[middle];

            if (codePoint < range.First)
            {
                high = middle - 1;
            }
            else if (codePoint > range.Last)
            {
                low = middle + 1;
            }
            else
            {
                return true;
            }
        }

        return false;
    }
}
