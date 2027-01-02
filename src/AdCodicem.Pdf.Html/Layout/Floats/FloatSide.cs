using System.Runtime.InteropServices;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>How far the floats of one side come in from it, all the way down.</summary>
/// <remarks>
/// No float starts above one that comes before it in the document (CSS 2.2, section 9.5.1, rule 5), and each is beside those that are there where it starts. So from
/// where the last one starts they only come in less and less: that is a stair, of which a float that is added takes away what it hides, and a place on it is found
/// without going through it. What is above is done with, and is only read: it takes going through, by what starts higher than the last float does.
/// </remarks>
internal sealed class FloatSide
{
    /// <summary>How long a stair may be for what only tries something to have a copy of it: no page of a document has as many floats side by side.</summary>
    private const int MostCopied = 64;

    /// <summary>
    /// How many steps are told apart, those of the stair and those of the past each: four pixels of a page for each, where every one is another than the next. Past that they
    /// are put together two by two, those that were there before once more each time, and what is beside some has the room there is beside all of them: a document could
    /// otherwise have each of its blocks go through as many as it has floats.
    /// </summary>
    internal const int MostSteps = 256;

    /// <summary>What is above where the last float starts: how far the floats come in from each of those places to the next.</summary>
    private readonly List<(LayoutUnit Top, LayoutUnit Edge)> _past = [];

    /// <summary>The stair, its lowest and narrowest step first.</summary>
    private readonly List<(LayoutUnit Bottom, LayoutUnit Edge)> _steps = [];

    /// <summary>Where the last float starts.</summary>
    private LayoutUnit _top = LayoutUnit.Min;

    /// <summary>Gets where the floats all end; null where there is none.</summary>
    internal LayoutUnit? Bottom { get; private set; }

    /// <summary>Gives one that is as this one is from a place on.</summary>
    /// <param name="top">The place.</param>
    /// <returns>The copy; null where it would be long.</returns>
    internal FloatSide? Copy(LayoutUnit top)
    {
        var first = Math.Max(IndexAt(top), 0);

        if (_steps.Count + _past.Count - first > MostCopied)
        {
            return null;
        }

        var copy = new FloatSide { _top = _top, Bottom = Bottom };
        copy._steps.AddRange(_steps);
        copy._past.AddRange(CollectionsMarshal.AsSpan(_past)[first..]);

        return copy;
    }

    /// <summary>Gives how far in the floats come at a place, or anywhere down to another.</summary>
    /// <param name="top">The place.</param>
    /// <param name="bottom">The other: what starts there is not counted, unless it is the place itself.</param>
    /// <returns>How far, from the side; null where none is there. And where that changes next at that place; null where it does not.</returns>
    internal (LayoutUnit? Edge, LayoutUnit? Until) Find(LayoutUnit top, LayoutUnit bottom)
    {
        if (top >= _top)
        {
            var step = StepAt(top);

            return step < 0 ? (null, null) : (_steps[step].Edge, _steps[step].Bottom);
        }

        var index = IndexAt(top);
        var until = TopOf(index + 1);
        var edge = index < 0 ? LayoutUnit.Min : _past[index].Edge;

        for (index++; TopOf(index) < bottom; index++)
        {
            if (index == _past.Count)
            {
                edge = _steps.Count == 0 ? edge : LayoutUnit.Longer(edge, _steps[^1].Edge);
                break;
            }

            edge = LayoutUnit.Longer(edge, _past[index].Edge);
        }

        return (edge == LayoutUnit.Min ? null : edge, until);
    }

    /// <summary>Says where the next float of either side starts: no other will above.</summary>
    /// <param name="top">The place.</param>
    internal void StartAt(LayoutUnit top)
    {
        while (_steps is [.., var (bottom, edge)] && bottom <= top)
        {
            Pass(edge);
            _steps.RemoveAt(_steps.Count - 1);
            _top = bottom;
        }

        if (top > _top)
        {
            Pass(_steps.Count == 0 ? LayoutUnit.Min : _steps[^1].Edge);
            _top = top;
        }
    }

    /// <summary>Adds a float that starts where the last did (<see cref="StartAt"/>).</summary>
    /// <param name="bottom">Where it ends.</param>
    /// <param name="edge">How far in it comes; <see cref="LayoutUnit.Min"/> where it takes no room.</param>
    internal void Add(LayoutUnit bottom, LayoutUnit edge)
    {
        Bottom = Bottom is { } lowest ? LayoutUnit.Longer(lowest, bottom) : bottom;

        if (bottom <= _top || edge == LayoutUnit.Min)
        {
            return;
        }

        // Those that come in more, which a margin less than nothing leaves there, hide all of it, or what of it is beside them.
        var (low, high) = (0, _steps.Count);

        while (low < high)
        {
            var middle = (low + high) / 2;
            (low, high) = _steps[middle].Edge > edge ? (low, middle) : (middle + 1, high);
        }

        if (low < _steps.Count && _steps[low].Bottom >= bottom)
        {
            return;
        }

        // It hides those that come in no more, and end no lower.
        var first = low;

        while (first > 0 && _steps[first - 1].Bottom <= bottom)
        {
            first--;
        }

        _steps.RemoveRange(first, low - first);

        if (first == 0 || _steps[first - 1].Edge < edge)
        {
            _steps.Insert(first, (bottom, edge));
        }

        if (_steps.Count > MostSteps)
        {
            // Of two, one ends lower and the other comes in more.
            Halve(_steps, static (lower, upper) => (lower.Place, upper.Edge));
        }
    }

    /// <summary>Gives the step that is at a place: the last whose end is under it.</summary>
    private int StepAt(LayoutUnit top)
    {
        var (low, high) = (0, _steps.Count);

        while (low < high)
        {
            var middle = (low + high) / 2;
            (low, high) = _steps[middle].Bottom > top ? (middle + 1, high) : (low, middle);
        }

        return low - 1;
    }

    /// <summary>Gives what of the past is at a place: the last that starts there or above.</summary>
    private int IndexAt(LayoutUnit top)
    {
        var (low, high) = (0, _past.Count);

        while (low < high)
        {
            var middle = (low + high) / 2;
            (low, high) = _past[middle].Top <= top ? (middle + 1, high) : (low, middle);
        }

        return low - 1;
    }

    private LayoutUnit TopOf(int index) => index < _past.Count ? _past[index].Top : _top;

    /// <summary>Puts in the past what goes from where the last float starts to where the next will.</summary>
    private void Pass(LayoutUnit edge)
    {
        if (_past is not [.., var last] || last.Edge != edge)
        {
            _past.Add((_top, edge));
        }

        if (_past.Count > MostSteps)
        {
            Halve(_past, static (upper, lower) => (upper.Place, LayoutUnit.Longer(upper.Edge, lower.Edge)));
        }
    }

    /// <summary>Puts steps together two by two.</summary>
    private static void Halve(List<(LayoutUnit Place, LayoutUnit Edge)> steps, Func<(LayoutUnit Place, LayoutUnit Edge), (LayoutUnit Place, LayoutUnit Edge), (LayoutUnit Place, LayoutUnit Edge)> both)
    {
        var count = 0;

        for (var index = 0; index < steps.Count; index += 2)
        {
            steps[count++] = index + 1 < steps.Count ? both(steps[index], steps[index + 1]) : steps[index];
        }

        steps.RemoveRange(count, steps.Count - count);
    }
}
