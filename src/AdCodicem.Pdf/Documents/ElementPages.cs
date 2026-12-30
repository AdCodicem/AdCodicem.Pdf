using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Gives the page the content of a structure element lies on: the one its <c>/Pg</c> names, or the first that something below it names, in
/// the order the document reads.
/// </summary>
/// <remarks>
/// An object is gone through once, whatever number of elements lead to it and are asked about: what it leads to is kept, and so is that it
/// leads to nothing. So is what each element written in place in the object at hand leads to, until the next (<see cref="Begin"/>). One that
/// leads back to itself, which no valid file writes, leads to nothing there. What is left to go through is a list, never a recursion. Of the
/// objects on it, the last are held, and the reader gives the others again when the search comes back to them: one is let go only once those
/// after it weigh as much as it does, so that what is read again is no more than what was read first.
/// </remarks>
/// <param name="ends">Gives the object a chain of references ends at.</param>
internal sealed class ElementPages(ChainEnds ends)
{
    private static readonly PdfName K = PdfName.Get("K");
    private static readonly PdfName Pg = PdfName.Get("Pg");

    private const int Few = 64;

    /// <summary>What the objects held may weigh in any case, in bytes.</summary>
    private const long MostHeld = 32 << 20;

    /// <summary>What a list or a dictionary weighs besides the values in it.</summary>
    private const int ContainerWeight = 256;

    private readonly ChainEnds _ends = ends;

    /// <summary>What each object gone through leads to; null for no page.</summary>
    private readonly Dictionary<PdfObjectId, PdfReference?> _known = [];

    /// <summary>What each container written in the object at hand leads to: null for no page.</summary>
    private Dictionary<PdfObject, PdfReference?> _inPlace = new(ReferenceEqualityComparer.Instance);

    /// <summary>What is being gone through, each in the one before it.</summary>
    private readonly List<Place> _path = [];

    /// <summary>The first place whose object is held, all those after it being held too, and what they weigh.</summary>
    private int _firstHeld;
    private long _held;

    /// <summary>Lets go of what the elements written in one object lead to, before another is asked about.</summary>
    public void Begin()
    {
        // Clearing takes as long as the most it ever held.
        if (_inPlace.Count > Few)
        {
            _inPlace = new(ReferenceEqualityComparer.Instance);
        }
        else
        {
            _inPlace.Clear();
        }
    }

    /// <summary>Gives the page the content of <paramref name="element"/> lies on, an element or a reference to one; null where nothing says it.</summary>
    public PdfReference? Of(PdfObject element)
    {
        // What a search left where it threw.
        _path.Clear();
        (_firstHeld, _held) = (0, 0);
        var page = Enter(element, isAtHand: true, out var current);

        while (page is null && _path is [.., var place])
        {
            if (place.Next == place.Kids)
            {
                _path.RemoveAt(_path.Count - 1);
                _held -= place.Weight;
                current = null;
                continue;
            }

            _path[^1] = place with { Next = place.Next + 1 };
            current ??= Reached(element);
            page = Enter(Kid(current, place.Next), place.IsAtHand, out var entered);

            // What is entered next is below this one: what came back at once leaves it at hand.
            current = entered ?? current;
        }

        if (page is not null)
        {
            Keep(element, page);
        }

        _path.Clear();
        return page;
    }

    /// <summary>Gives the value of the last place of the path, from the last object a reference leads to on the way: held, or read again.</summary>
    private PdfObject Reached(PdfObject element)
    {
        var last = _path.Count - 1;
        var from = last;

        while (from > 0 && _path[from].Reference is null)
        {
            from--;
        }

        var value = _path[from].Held ?? (_path[from].Reference ?? element).Resolve();

        if (_path[from] is { Reference: not null, Held: null })
        {
            Hold(from, value);
        }

        for (; from < last; from++)
        {
            value = Kid(value, _path[from].Next - 1);
        }

        return value;
    }

    /// <summary>Holds the object of a place, the last a reference leads to, and lets go of the first held where they weigh too much.</summary>
    private void Hold(int at, PdfObject value)
    {
        var (_, containers, size) = PageResources.Measure(value, long.MaxValue);
        var weight = size + ((containers + 1) * ContainerWeight);
        _path[at] = _path[at] with { Held = value, Weight = weight };
        _firstHeld = Math.Min(_firstHeld, at);
        _held += weight;

        while (_held > MostHeld && _firstHeld < at && _path[_firstHeld] is var first && _held - first.Weight >= first.Weight)
        {
            _path[_firstHeld++] = first with { Held = null, Weight = 0 };
            _held -= first.Weight;
        }
    }

    /// <summary>
    /// Gives the page <paramref name="raw"/> names, or is known to lead to; else has what is below it gone through next, and gives what it is
    /// in <paramref name="entered"/>.
    /// </summary>
    private PdfReference? Enter(PdfObject raw, bool isAtHand, out PdfObject? entered)
    {
        var reference = raw as PdfReference;
        entered = null;

        if (reference is not null && _ends.Of(reference) is var id && !_known.TryAdd(id, null))
        {
            return _known[id];
        }

        // Past a reference, another object holds it, which nothing is to keep.
        isAtHand &= reference is null;

        if (isAtHand && _inPlace.TryGetValue(raw, out var led))
        {
            return led;
        }

        var value = raw.Resolve();
        var page = (value as PdfDictionary).GetRaw(Pg) as PdfReference;
        var kids = value is PdfArray array ? array.Count : (value as PdfDictionary).GetRaw(K) is null ? 0 : 1;

        if (page is null && kids == 0)
        {
            return null;
        }

        Keep(raw, isAtHand, page);

        if (page is null)
        {
            _path.Add(new Place(reference, isAtHand, kids));

            if (reference is not null)
            {
                Hold(_path.Count - 1, value);
            }

            entered = value;
        }

        return page;
    }

    /// <summary>Keeps that all that is being gone through, from <paramref name="element"/>, leads to <paramref name="page"/>.</summary>
    private void Keep(PdfObject element, PdfReference page)
    {
        // Those at hand come first, each in the one before it.
        var value = element;

        foreach (var place in _path)
        {
            Keep(place.Reference ?? value, place.IsAtHand, page);
            value = place.IsAtHand ? Kid(value, place.Next - 1) : value;
        }
    }

    private void Keep(PdfObject raw, bool isAtHand, PdfReference? page)
    {
        if (raw is PdfReference reference)
        {
            _known[_ends.Of(reference)] = page;
        }
        else if (isAtHand)
        {
            _inPlace[raw] = page;
        }
    }

    /// <summary>Gives what is below <paramref name="value"/> at a place of its own: an item of a list, or what an element's <c>/K</c> is.</summary>
    private static PdfObject Kid(PdfObject value, int at) => value switch
    {
        PdfArray items when at < items.Count => items[at],
        PdfDictionary element => element.GetRaw(K) ?? PdfNull.Instance,
        _ => PdfNull.Instance,
    };

    /// <summary>
    /// An object being gone through, by where it is: a chain of elements is as long as the file makes it, and what each holds would all stay in
    /// memory with it.
    /// </summary>
    /// <param name="Reference">What leads to it, where it is not written in the one before it.</param>
    /// <param name="IsAtHand">Whether it is written in place in the object at hand.</param>
    /// <param name="Kids">How many are below it.</param>
    /// <param name="Next">The first of them left to go through.</param>
    /// <param name="Held">What it is, while it is held; null for one written in another, or let go.</param>
    /// <param name="Weight">What it weighs, while it is held.</param>
    private readonly record struct Place(PdfReference? Reference, bool IsAtHand, int Kids, int Next = 0, PdfObject? Held = null, long Weight = 0);
}
