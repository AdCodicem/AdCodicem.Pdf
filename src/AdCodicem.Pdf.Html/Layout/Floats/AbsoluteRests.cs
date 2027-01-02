namespace AdCodicem.Pdf.Html.Layout;

/// <summary>What of the absolutely positioned boxes of a document is under the end of the pages made so far. One may be thousands of pages down: none is looked at until its page comes.</summary>
internal sealed class AbsoluteRests
{
    private readonly PriorityQueue<AbsoluteRest, (long Top, long Order)> _rests = new();

    /// <summary>How high the pages made are, one under the other, as <see cref="LayoutUnit.Count"/> has it.</summary>
    private long _passed;

    private long _order;

    /// <summary>Gets how many there are.</summary>
    internal int Count => _rests.Count;

    /// <summary>Takes what starts on the page that comes.</summary>
    /// <param name="height">The height of the page.</param>
    /// <returns>It, from the top of the page, in the order it was added.</returns>
    internal List<AbsoluteRest> TakeOf(LayoutUnit height)
    {
        List<(long Order, AbsoluteRest One)> taken = [];

        while (_rests.TryPeek(out var rest, out var place) && place.Top - _passed < height.Count)
        {
            _rests.Dequeue();
            taken.Add((place.Order, rest with { Top = new LayoutUnit((int)(place.Top - _passed)) }));
        }

        taken.Sort(static (one, other) => one.Order.CompareTo(other.Order));

        return taken.ConvertAll(static one => one.One);
    }

    /// <summary>Ends a page: what is under its end is for those that come.</summary>
    /// <param name="root">What is on the page; null for nothing.</param>
    /// <param name="page">The page.</param>
    internal void EndPage(PlacedFragment? root, PageRun page)
    {
        if (page.HasAbsoluteRests && root is { } whole)
        {
            Gather(whole);
        }

        _passed += page.Height.Count;
    }

    private void Gather(in PlacedFragment root)
    {
        var open = new Stack<(PlacedFragment Placed, Holder? Around)>([(root, null)]);

        while (open.TryPop(out var next))
        {
            var (placed, holder) = next;
            var fragment = placed.Fragment;

            if (fragment is BoxFragment { Box: var box })
            {
                holder = new Holder(holder, box, placed.Left, placed.Fragment.Width, shift: default);
            }

            if (fragment is BoxFragment { Asides: var asides })
            {
                for (var index = asides.Count - 1; index >= 0; index--)
                {
                    if (asides[index].Placed is { } aside)
                    {
                        open.Push((Moved(aside, placed), holder));
                    }
                }

                foreach (var aside in asides)
                {
                    if (aside.Rest is { } rest)
                    {
                        _rests.Enqueue(rest with { Left = placed.Left + rest.Left, What = rest.What with { In = holder } }, (_passed + (placed.Top + rest.Top).Count, _order++));
                    }
                }
            }

            for (var index = fragment.Children.Count - 1; index >= 0; index--)
            {
                open.Push((Moved(fragment.Children[index], placed), holder));
            }
        }

        static PlacedFragment Moved(in PlacedFragment child, in PlacedFragment around) => child with { Left = around.Left + child.Left, Top = around.Top + child.Top };
    }
}
