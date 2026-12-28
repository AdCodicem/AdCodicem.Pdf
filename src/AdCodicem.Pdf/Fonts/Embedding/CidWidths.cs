using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Fonts.Embedding;

/// <summary>The widths of a font keyed by CIDs, in the shortest of the forms PDF has (ISO 32000-1, 9.7.4.3).</summary>
internal static class CidWidths
{
    /// <summary>As many equal widths as take fewer bytes as a range, <c>first last width</c>, than one by one, brackets reopened after it.</summary>
    private const int LeastRange = 4;

    /// <summary>Gives the width most glyphs have, the least of those as many have: <c>/DW</c>.</summary>
    public static int MostFrequent(ReadOnlySpan<int> widths)
    {
        var sorted = widths.ToArray();
        Array.Sort(sorted);
        var (most, usual) = (0, 0);

        for (var (start, at) = (0, 1); at <= sorted.Length; at++)
        {
            if (at < sorted.Length && sorted[at] == sorted[start])
            {
                continue;
            }

            (most, usual) = at - start > most ? (at - start, sorted[start]) : (most, usual);
            start = at;
        }

        return usual;
    }

    /// <summary>Gives <c>/W</c>: the widths, by CID from 0, that are not <paramref name="usual"/>.</summary>
    public static PdfArray Write(ReadOnlySpan<int> widths, int usual)
    {
        var array = new PdfArray();
        PdfArray? list = null;

        for (var cid = 0; cid < widths.Length;)
        {
            var width = widths[cid];
            var length = 1;

            while (cid + length < widths.Length && widths[cid + length] == width)
            {
                length++;
            }

            if (width == usual)
            {
                list = null;
            }
            else if (length >= LeastRange)
            {
                array.Add(PdfInteger.Create(cid));
                array.Add(PdfInteger.Create(cid + length - 1));
                array.Add(PdfInteger.Create(width));
                list = null;
            }
            else
            {
                if (list is null)
                {
                    array.Add(PdfInteger.Create(cid));
                    array.Add(list = new PdfArray());
                }

                for (var i = 0; i < length; i++)
                {
                    list.Add(PdfInteger.Create(width));
                }
            }

            cid += length;
        }

        return array;
    }
}
