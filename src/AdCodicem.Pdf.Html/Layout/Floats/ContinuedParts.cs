using AdCodicem.Pdf.Html.Boxes;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>What a page has of the boxes that pages before have a part of.</summary>
internal sealed class ContinuedParts
{
    private readonly Dictionary<Box, (BoxFragment Part, LayoutUnit Left, LayoutUnit Top)> _parts = new(ReferenceEqualityComparer.Instance);

    /// <summary>Them all, each before those in it.</summary>
    private readonly List<BoxFragment> _all = [];

    /// <summary>Takes note of those in something, and of itself.</summary>
    /// <param name="placed">It, from the left and the top of the page.</param>
    internal void Look(in PlacedFragment placed)
    {
        var open = new Stack<PlacedFragment>([placed]);

        while (open.TryPop(out var next))
        {
            // An image that is cut holds nothing.
            if (next.Fragment is not BoxFragment part)
            {
                continue;
            }

            _parts.TryAdd(part.Box, (part, next.Left, next.Top));
            _all.Add(part);

            foreach (var child in part.Children)
            {
                LookIn(child, next);
            }

            foreach (var aside in part.Asides)
            {
                if (aside.Placed is { } one)
                {
                    LookIn(one, next);
                }
            }
        }

        void LookIn(in PlacedFragment child, in PlacedFragment around)
        {
            if (child.Fragment is BoxFragment { HasStart: false })
            {
                open.Push(new PlacedFragment(around.Left + child.Left, around.Top + child.Top, child.Fragment));
            }
        }
    }

    /// <summary>Gives what the page has of a box.</summary>
    /// <param name="box">The box.</param>
    /// <returns>What it has.</returns>
    internal RestPlaces.Extent ExtentOf(Box box) =>
        !_parts.TryGetValue(box, out var found) ? RestPlaces.Extent.None
        : found.Part.HasEnd && Holder.CutsDown(box) ? RestPlaces.Extent.Last
        : RestPlaces.Extent.Part;

    /// <summary>Puts in them what the pages before left.</summary>
    /// <param name="given">It, from the left and the top of the page, each with the box it is in.</param>
    internal void Add(IReadOnlyList<(Box Box, Aside Aside)> given)
    {
        foreach (var group in given.GroupBy(static one => one.Box, ReferenceEqualityComparer.Instance))
        {
            var (part, left, top) = _parts[(Box)group.Key!];
            part.Add(group.Select(one => one.Aside.Moved(LayoutUnit.Zero - left, LayoutUnit.Zero - top)));
        }

        for (var index = _all.Count - 1; index >= 0; index--)
        {
            _all[index].Settle();
        }
    }
}
