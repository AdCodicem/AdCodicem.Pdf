using System.Globalization;

namespace AdCodicem.Pdf.Documents;

/// <summary>Finds where a document made of parts lists each page, under a <see cref="PdfPageOrder"/> other than the parts' own.</summary>
internal static class PageOrdering
{
    /// <summary>The most parts whose counts a report entry gives.</summary>
    private const int MaxListed = 8;

    /// <summary>
    /// Gives the place in the document written of each page, by its rank among the pages the parts give, one part after the
    /// other: groups of <paramref name="groupSize"/> pages of each part in turn, a part that runs out passed over.
    /// </summary>
    /// <param name="pages">The pages each part gives.</param>
    /// <param name="total">How many they are in all.</param>
    /// <param name="groupSize">How many pages of a part come before the next part's turn.</param>
    public static int[] Collate(int[][] pages, int total, int groupSize)
    {
        var places = new int[total];

        // The parts with pages left, each with the rank of its first page and how many it gave: one that runs out leaves the
        // list, so that a turn costs the pages it places, not the parts there were.
        var left = new List<(int Start, int Length, int Given)>(pages.Length);
        var start = 0;

        foreach (var part in pages)
        {
            left.Add((start, part.Length, 0));
            start += part.Length;
        }

        for (var place = 0; place < total;)
        {
            var kept = 0;

            for (var p = 0; p < left.Count; p++)
            {
                var (first, length, given) = left[p];
                var taken = Math.Min(groupSize, length - given);

                for (var i = 0; i < taken; i++)
                {
                    places[first + given + i] = place++;
                }

                if (given + taken < length)
                {
                    left[kept++] = (first, length, given + taken);
                }
            }

            left.RemoveRange(kept, left.Count - kept);
        }

        return places;
    }

    /// <summary>Gives the entry that says the parts do not give the same number of pages; null where they do.</summary>
    public static PdfOperationEntry? Uneven(int[][] pages)
    {
        if (Array.TrueForAll(pages, part => part.Length == pages[0].Length))
        {
            return null;
        }

        var counts = string.Join(", ", pages.Take(MaxListed).Select(part => part.Length.ToString(CultureInfo.InvariantCulture)));
        var more = pages.Length > MaxListed ? ", …" : string.Empty;
        return new PdfOperationEntry(
            PdfOperationCode.PageCountsUneven,
            $"The parts taken in turn do not give the same number of pages ({counts}{more}): the pages left once a part ran out follow without it.",
            null,
            null,
            null);
    }
}
