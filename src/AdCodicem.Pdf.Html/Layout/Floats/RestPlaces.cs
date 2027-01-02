using AdCodicem.Pdf.Html.Boxes;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Finds where what the pages before left of what is out of the flow is drawn on the next: in the innermost of the boxes it is in that goes on there, and, for those that have ended, in a part of them that shows nothing of their own.</summary>
/// <param name="on">Gives what of a box is on the page.</param>
internal sealed class RestPlaces(Func<Box, RestPlaces.Extent> on)
{
    private readonly Dictionary<Holder, Place> _places = new(ReferenceEqualityComparer.Instance);
    private readonly List<(Box Box, Aside Aside)> _given = [];
    private readonly List<BoxFragment> _made = [];
    private readonly Stack<Holder> _open = [];

    /// <summary>What a page has of a box.</summary>
    internal enum Extent
    {
        /// <summary>Nothing: it ended above.</summary>
        None,

        /// <summary>A part of it.</summary>
        Part,

        /// <summary>The last of it, which cuts what is under it.</summary>
        Last,
    }

    /// <summary>Gets what is in each of the boxes that go on, from the left and the top that all is counted from.</summary>
    internal IReadOnlyList<(Box Box, Aside Aside)> Given => _given;

    /// <summary>Gets how many parts of boxes that have ended were made.</summary>
    internal int Made => _made.Count;

    /// <summary>Gives the place of what is in a box.</summary>
    /// <param name="holder">The box.</param>
    /// <returns>The place.</returns>
    internal Place Of(Holder holder)
    {
        Place? place = null;

        for (var at = holder; at is not null && !_places.TryGetValue(at, out place); at = at.Around)
        {
            _open.Push(at);
        }

        while (_open.TryPop(out var at))
        {
            _places.Add(at, place = In(at, place));
        }

        return place!;
    }

    /// <summary>Says that all is at its place.</summary>
    internal void End()
    {
        // Those in another come after it.
        for (var index = _made.Count - 1; index >= 0; index--)
        {
            _made[index].Settle();
        }
    }

    private Place In(Holder holder, Place? around)
    {
        var extent = on(holder.Box);

        if (around is null || extent != Extent.None)
        {
            return new Place(this, holder.Box, asides: null, default, isHidden: false, isLast: around is { IsLast: true } || extent == Extent.Last);
        }

        if (!holder.IsSeen || around.IsHidden)
        {
            return around;
        }

        if (holder.IsCutting)
        {
            // What it does not contain is still to be placed, by what is around.
            return new Place(this, around.Box, asides: null, default, isHidden: true, isLast: true);
        }

        List<Aside> asides = [];
        var part = new BoxFragment(holder.Box, holder.Width, LayoutUnit.Zero, default, default, [], firstLine: null, asides, hasStart: false, hasEnd: false);
        _made.Add(part);
        around.Add(new PlacedFragment(holder.Left + holder.Shift.Left, holder.Shift.Top, part), rest: null, isFloat: !StackingOrder.IsPositioned(holder.Box.Style));

        return new Place(this, around.Box, asides, holder.Left, isHidden: false, around.IsLast);
    }

    /// <summary>A place.</summary>
    /// <param name="places">Those of the page.</param>
    /// <param name="box">The box that what is there is in.</param>
    /// <param name="asides">What is in the part made of the box; null where the page has one of its own.</param>
    /// <param name="left">Where that part starts.</param>
    /// <param name="isHidden">Whether nothing there shows.</param>
    /// <param name="isLast">Whether nothing of it shows on the pages that come.</param>
    internal sealed class Place(RestPlaces places, Box box, List<Aside>? asides, LayoutUnit left, bool isHidden, bool isLast)
    {
        /// <summary>Gets the box that what is there is in.</summary>
        internal Box Box { get; } = box;

        /// <summary>Gets whether nothing there shows.</summary>
        internal bool IsHidden { get; } = isHidden;

        /// <summary>Gets whether nothing of it shows on the pages that come.</summary>
        internal bool IsLast { get; } = isLast;

        /// <summary>Puts something there.</summary>
        /// <param name="placed">It; null where the page shows nothing of it.</param>
        /// <param name="rest">What is left of it for the pages that come.</param>
        /// <param name="isFloat">Whether it is a float.</param>
        internal void Add(PlacedFragment? placed, AbsoluteRest? rest, bool isFloat)
        {
            var aside = new Aside(line: -1, isFloat) { Placed = placed, Rest = IsLast ? null : rest };

            if (IsHidden || aside is { Placed: null, Rest: null })
            {
                return;
            }

            if (asides is null)
            {
                places._given.Add((Box, aside));
            }
            else
            {
                asides.Add(aside.Moved(LayoutUnit.Zero - left, LayoutUnit.Zero));
            }
        }
    }
}
