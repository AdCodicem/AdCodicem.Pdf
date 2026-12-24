namespace AdCodicem.Pdf.Documents;

/// <summary>Finds where the bookmarks of a document cut it into parts (M07, <i>Split strategies</i>).</summary>
/// <remarks>
/// <para>
/// The items at one level that land on a page of the document mark where parts start, by page and then in the outline's
/// order; the pages before the first mark are a part of their own, which no item opens. Items on one page open one part
/// together: apart, all but the last would be empty.
/// </para>
/// <para>
/// An item at the level that lands nowhere marks nothing. It goes, with the items below it, to the part that holds the page
/// the first of them that lands lands on; one none of whose items lands goes with no part. An item above the level marks
/// nothing either: it is in no part's outline.
/// </para>
/// <para>
/// The outline is a value read under <see cref="PdfReaderLimits.MaxOutlineLength"/>, a tree without loops; it is walked with
/// explicit stacks, each item at most twice, whatever its depth.
/// </para>
/// </remarks>
internal static class OutlineSplit
{
    /// <summary>Cuts a document of <paramref name="pageCount"/> pages where the items of <paramref name="outline"/> at <paramref name="level"/> land.</summary>
    /// <param name="outline">The document's outline.</param>
    /// <param name="level">The level of the items that mark parts, counted from 1.</param>
    /// <param name="pageCount">How many pages the document has, above zero.</param>
    /// <param name="joined">Whether the pages before the first mark start its part, rather than be one of their own.</param>
    /// <returns>The parts, by page, every page in one of them, and what the cut left aside.</returns>
    public static Found Find(PdfOutline outline, int level, int pageCount, bool joined = false)
    {
        var marks = new List<(int Page, int Place, PdfOutlineItem Item)>();
        var unmarked = new List<(int Page, int Place, PdfOutlineItem Item)>();
        var (left, reordered, furthest, place) = (0, 0, 0, 0);

        foreach (var (item, at) in Down(outline, level))
        {
            if (at < level)
            {
                left++;
            }
            else if (PageOf(item, pageCount) is { } page)
            {
                marks.Add((page, place++, item));
                reordered += page < furthest ? 1 : 0;
                furthest = Math.Max(furthest, page);
            }
            else if (FirstBelow(item, pageCount) is { } below)
            {
                unmarked.Add((below, place++, item));
            }
            else
            {
                left++;
            }
        }

        // OrderBy keeps the outline's order among the items of one page.
        var parts = new List<Part>();

        foreach (var (page, at, item) in marks.OrderBy(static mark => mark.Page))
        {
            if (parts.Count == 0 && page > 0 && !joined)
            {
                parts.Add(new Part(0));
            }

            if (parts.Count == 0 || parts[^1].Mark != page)
            {
                parts.Add(new Part(parts.Count == 0 ? 0 : page) { Mark = page });
            }

            parts[^1].Openers.Add(item);
            parts[^1].Items.Add((at, item));
        }

        if (parts.Count == 0)
        {
            parts.Add(new Part(0));
        }

        for (var at = 0; at < parts.Count; at++)
        {
            parts[at].End = at + 1 < parts.Count ? parts[at + 1].First : pageCount;
        }

        foreach (var (page, at, item) in unmarked)
        {
            Holding(parts, page).Items.Add((at, item));
        }

        return new Found(parts, left, reordered);
    }

    /// <summary>Gives the items of <paramref name="outline"/> down to <paramref name="level"/>, in the outline's order, each with its level.</summary>
    private static IEnumerable<(PdfOutlineItem Item, int Level)> Down(PdfOutline outline, int level)
    {
        var pending = new Stack<(IReadOnlyList<PdfOutlineItem> Items, int At)>();
        pending.Push((outline.Items, 0));

        while (pending.TryPop(out var open))
        {
            if (open.At == open.Items.Count)
            {
                continue;
            }

            pending.Push(open with { At = open.At + 1 });
            var item = open.Items[open.At];

            // The stack holds a list for each level entered: the item's own level is their count.
            var at = pending.Count;
            yield return (item, at);

            if (at < level)
            {
                pending.Push((item.Children, 0));
            }
        }
    }

    /// <summary>Gives the page the first item below <paramref name="item"/> that lands lands on, in the outline's order.</summary>
    private static int? FirstBelow(PdfOutlineItem item, int pageCount)
    {
        var pending = new Stack<(IReadOnlyList<PdfOutlineItem> Items, int At)>();
        pending.Push((item.Children, 0));

        while (pending.TryPop(out var open))
        {
            if (open.At == open.Items.Count)
            {
                continue;
            }

            pending.Push(open with { At = open.At + 1 });

            if (PageOf(open.Items[open.At], pageCount) is { } page)
            {
                return page;
            }

            pending.Push((open.Items[open.At].Children, 0));
        }

        return null;
    }

    private static int? PageOf(PdfOutlineItem item, int pageCount)
    {
        var destination = item.Target switch
        {
            PdfPageTarget target => target.Destination,
            PdfNamedDestinationTarget target => target.Destination,
            PdfRemoteTarget or PdfEmbeddedTarget or PdfUriTarget or PdfOtherTarget or null => null,
        };
        return destination is { Page.Value: var page } && page < pageCount ? page : null;
    }

    /// <summary>Gives the part that holds <paramref name="page"/>, by halving: the parts hold every page once, in order.</summary>
    private static Part Holding(List<Part> parts, int page)
    {
        var (low, high) = (0, parts.Count - 1);

        while (low < high)
        {
            var middle = low + ((high - low + 1) / 2);
            (low, high) = parts[middle].First <= page ? (middle, high) : (low, middle - 1);
        }

        return parts[low];
    }

    /// <summary>What a document is cut into.</summary>
    /// <param name="Parts">The parts, by page.</param>
    /// <param name="LeftOut">How many items above the level, or at it with nothing that lands, are in no part.</param>
    /// <param name="Reordered">How many items that mark a part land on a page before one an item before them marks.</param>
    internal readonly record struct Found(List<Part> Parts, int LeftOut, int Reordered);

    /// <summary>A part: its pages, and the items it is made of.</summary>
    /// <param name="first">Its first page, counted from 0.</param>
    internal sealed class Part(int first)
    {
        /// <summary>Gets the first page, counted from 0.</summary>
        public int First { get; } = first;

        /// <summary>Gets or sets the page after the last.</summary>
        public int End { get; set; }

        /// <summary>Gets the page its items mark: its first, or a later one where the pages before the first mark are joined to it; -1 where none does.</summary>
        public int Mark { get; init; } = -1;

        /// <summary>Gets the items that land on the page marked and open the part: none for the pages before the first mark, several where they are joined.</summary>
        public List<PdfOutlineItem> Openers { get; } = [];

        /// <summary>
        /// Gets the part's own items, each with its place in the outline: those that open it, and those that land nowhere, whose
        /// first item below that lands lands in the part.
        /// </summary>
        public List<(int Place, PdfOutlineItem Item)> Items { get; } = [];

        /// <summary>Gives the part's own items, in the outline's order.</summary>
        public PdfOutlineItem[] Outline() => [.. Items.OrderBy(static item => item.Place).Select(static item => item.Item)];
    }
}
