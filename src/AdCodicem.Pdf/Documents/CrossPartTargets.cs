using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Where the links of a split's parts that lead to a page of another part lead once the parts are files of their own (M07,
/// <i>Cross-part links</i>): the other part's file, and the named destination that part holds for them.
/// </summary>
/// <remarks>
/// <para>
/// <b>Analysis.</b> A part written before the one that links to it must hold the destination already, so the links of every
/// part are read before any is written (<see cref="Collect"/>): each annotation of its pages, each bookmark of its outline. A
/// link that names a destination of the document keeps the name, which the other part keeps with its page; an explicit
/// destination, a name another key reads as too — one of which a part may rename —, or a key past <see cref="MaxName"/>
/// bytes, is given a name of its own, <c>page-12</c> then <c>page-12-2</c>, one for all the links that lead to the same place.
/// </para>
/// <para>
/// <b>Write.</b> Each part's <see cref="DestinationMap"/> asks where a destination it does not hold leads
/// (<see cref="View.Find"/>), and leads there what an annotation or a bookmark runs first; its merge of the destinations
/// writes those created for it (<see cref="View.Created"/>). An action that runs after another, or at an event as when a page is opened, leads nowhere, as in any copy: opening a part
/// never opens another.
/// </para>
/// <para>
/// What it holds is a name and a few numbers for each place links lead to, and the names the document gives. Each part's
/// annotations are read once a part, those pages share once for them all, under the split's own guard
/// (<see cref="DocumentReads"/>).
/// </para>
/// </remarks>
internal sealed class CrossPartTargets
{
    private static readonly PdfName A = PdfName.Get("A");
    private static readonly PdfName D = PdfName.Get("D");
    private static readonly PdfName Dest = PdfName.Get("Dest");
    private static readonly PdfName GoTo = PdfName.Get("GoTo");
    private static readonly PdfName Link = PdfName.Get("Link");
    private static readonly PdfName S = PdfName.Get("S");

    /// <summary>
    /// The longest key, in bytes, a link across parts names a destination by. Each link to a file is written with the key it
    /// opens, so that one long key many links share would be written with every one: past this, the place is given a name of
    /// its own, <c>page-12</c>. It refuses nothing, and is no guard.
    /// </summary>
    private const int MaxName = 255;

    private readonly ReferenceChain _chain = new();

    /// <summary>Where each destination that is an object of its own leads, and each action.</summary>
    private readonly Dictionary<PdfObjectId, Place?> _places = [];

    private readonly Dictionary<PdfObjectId, Place?> _actions = [];

    private readonly PdfDocument _document;
    private readonly DestinationReader _destinations;

    /// <summary>The first part that holds each page, by the page; -1 for none.</summary>
    private readonly int[] _holders;

    /// <summary>The first page of the document that is each page's object, by the page: itself, but where the page tree lists an object twice.</summary>
    private readonly int[] _firsts;

    /// <summary>The last part collected that holds each page, by the page: one that holds its target needs no other.</summary>
    private readonly int[] _collected;

    /// <summary>The name created for each place links lead to, by the text <see cref="KeyOf"/> gives the place: a table a file cannot crowd.</summary>
    private readonly Dictionary<string, string> _names = new(StringComparer.Ordinal);

    /// <summary>The number the last name created for each page ended with.</summary>
    private readonly Dictionary<int, int> _suffixes = new(SeededComparer.Instance);

    private readonly Dictionary<int, List<(PdfString Name, PdfDestination Destination)>> _created = new(SeededComparer.Instance);

    /// <summary>Finds which part holds each page of <paramref name="document"/>.</summary>
    /// <param name="document">The document split.</param>
    /// <param name="parts">The pages of each part.</param>
    public CrossPartTargets(PdfDocument document, List<SplitPages> parts)
    {
        _document = document;
        _destinations = new DestinationReader(document);
        _holders = new int[document.Pages.Count];
        _collected = new int[_holders.Length];
        Array.Fill(_holders, -1);
        Array.Fill(_collected, -1);

        // A page object the tree lists twice is one page to what names it: the first listed.
        var list = document.Pages.Listed();
        var firsts = new Dictionary<PdfObjectId, int>(list.Count);
        _firsts = new int[_holders.Length];

        for (var page = 0; page < _firsts.Length; page++)
        {
            _firsts[page] = list[page].Id is { Number: > 0 } id && !firsts.TryAdd(id, page) ? firsts[id] : page;
        }

        for (var part = parts.Count - 1; part >= 0; part--)
        {
            foreach (var page in parts[part].Pages)
            {
                _holders[_firsts[page]] = part;
            }
        }
    }

    /// <summary>
    /// Creates a destination for each place of another part that an annotation on a page of part <paramref name="part"/>, or an
    /// item of its outline, leads to and no name leads to already.
    /// </summary>
    /// <param name="part">The part, counted from 0.</param>
    /// <param name="pages">Its pages and its outline.</param>
    public void Collect(int part, SplitPages pages)
    {
        foreach (var page in pages.Pages)
        {
            _collected[_firsts[page]] = part;
        }

        var chain = new ReferenceChain();
        var arrays = new HashSet<PdfObjectId>();
        var annotations = new HashSet<PdfObjectId>();

        foreach (var index in pages.Pages)
        {
            var page = _document.Pages[(PdfPageIndex)index];

            if (page.Dictionary.GetRaw(PdfName.Annots) is not { } held || Once(held, arrays, chain) is not PdfArray array)
            {
                continue;
            }

            foreach (var element in array)
            {
                _document.Reader.Monitor.Check();

                if (Once(element, annotations, chain).AsDictionary() is { } annotation && PlaceOf(annotation) is { } place)
                {
                    Create(part, place);
                }
            }
        }

        foreach (var item in Items(pages.Outline ?? []))
        {
            _document.Reader.Monitor.Check();

            switch (item.Target)
            {
                case PdfPageTarget target:
                    Create(part, new Place(target.Destination, IsNamed: false));
                    break;
                case PdfNamedDestinationTarget { Destination: { } destination, Name: var name }:
                    Create(part, new Place(destination, KeptName(name) is not null));
                    break;
            }
        }
    }

    /// <summary>Gives what part <paramref name="part"/> is written with, its files named by <paramref name="files"/>.</summary>
    public View For(int part, IReadOnlyList<PdfSplitPart> files) =>
        new(this, _created.GetValueOrDefault(part) ?? [], page => files[_holders[page]].FileName);

    /// <summary>
    /// Gives what the pages from <paramref name="start"/> up to <paramref name="end"/>, excluded, are written with as one part,
    /// of targets collected with a part for each page, to measure them before the parts are known: every name another page may need
    /// of them, and each file under the name <paramref name="file"/> gives for the page a link leads to. The part they make in the
    /// end holds no more names, and none longer.
    /// </summary>
    public View ForPages(int start, int end, Func<int, string> file)
    {
        var created = new List<(PdfString Name, PdfDestination Destination)>();

        for (var page = start; page < end; page++)
        {
            created.AddRange(_created.GetValueOrDefault(page) ?? []);
        }

        return new View(this, created, file);
    }

    /// <summary>
    /// Gives where an annotation leads within its document: a link's <c>/Dest</c>, or a go-to action's <c>/D</c>; null for
    /// nowhere. An action or a destination that is an object of its own is looked up once, however many annotations share it.
    /// </summary>
    private Place? PlaceOf(PdfDictionary annotation) =>
        annotation.GetRaw(PdfName.Subtype) is PdfName subtype && subtype == Link && annotation.GetRaw(Dest) is { } destination ? PlaceAt(destination)
        : annotation.GetRaw(A) is { } action ? Memoized(action, _actions, static (targets, held) =>
            held.AsDictionary() is { } run && run.GetRaw(S) is PdfName type && type == GoTo && run.GetRaw(D) is { } led ? targets.PlaceAt(led) : null)
        : null;

    private Place? PlaceAt(PdfObject destination) => Memoized(destination, _places, static (targets, held) =>
        targets._destinations.Read(held) is { } read ? new Place(read, targets.NameOf(held) is not null) : null);

    private Place? Memoized(PdfObject value, Dictionary<PdfObjectId, Place?> memo, Func<CrossPartTargets, PdfObject, Place?> read)
    {
        if (value is not PdfReference reference)
        {
            return read(this, value);
        }

        if (!_chain.TryRecall(reference, memo, out var key, out var place))
        {
            place = read(this, _chain.Value(reference, key));
            ReferenceChain.Remember(reference, memo, key, place);
        }

        return place;
    }

    /// <summary>
    /// Gives the name <paramref name="destination"/> is, as the part that holds its page keeps it; null for an explicit one,
    /// or a name it is not trusted to keep: by its text alone, as a bookmark's is, whatever encodes it.
    /// </summary>
    private PdfString? NameOf(PdfObject destination) =>
        destination is PdfName or PdfString ? KeptName(NameKeys.TextOf(DestinationReader.KeyOf(destination))) : null;

    /// <summary>
    /// Gives the key of the document's one name that reads as <paramref name="text"/>; null for none, for several, or for one
    /// past <see cref="MaxName"/> bytes.
    /// </summary>
    private PdfString? KeptName(string text) => _destinations.SoleKey(text) is { Bytes.Length: <= MaxName } key ? key : null;

    /// <summary>Gives <paramref name="value"/> resolved, the first time what holds it is met; null after that, and where it is cut.</summary>
    private static PdfObject? Once(PdfObject value, HashSet<PdfObjectId> met, ReferenceChain chain) =>
        value is not PdfReference reference ? value
        : chain.Holder(reference) is { } holder && met.Add(holder) ? chain.Value(reference, holder)
        : null;

    /// <summary>Gives <paramref name="roots"/> and the items below them, with a stack of their own: an outline may be of any depth.</summary>
    internal static IEnumerable<PdfOutlineItem> Items(IReadOnlyList<PdfOutlineItem> roots)
    {
        var pending = new Stack<IReadOnlyList<PdfOutlineItem>>();
        pending.Push(roots);

        while (pending.TryPop(out var items))
        {
            foreach (var item in items)
            {
                yield return item;

                if (item.Children.Count > 0)
                {
                    pending.Push(item.Children);
                }
            }
        }
    }

    /// <summary>Creates a name for <paramref name="place"/>, which something of part <paramref name="part"/> leads to, where it needs one.</summary>
    private void Create(int part, Place place)
    {
        var destination = place.Destination;
        var page = _firsts[destination.Page.Value];

        if (_collected[page] == part || !IsHeld(page) || place.IsNamed || _names.ContainsKey(KeyOf(destination)))
        {
            return;
        }

        string created;

        do
        {
            var suffix = _suffixes.GetValueOrDefault(page) + 1;
            _suffixes[page] = suffix;
            created = suffix == 1
                ? string.Create(CultureInfo.InvariantCulture, $"page-{page + 1}")
                : string.Create(CultureInfo.InvariantCulture, $"page-{page + 1}-{suffix}");
        }
        while (_destinations.Holds(created));

        _names.Add(KeyOf(destination), created);

        if (!_created.TryGetValue(_holders[page], out var held))
        {
            _created.Add(_holders[page], held = []);
        }

        held.Add((PdfString.FromText(created), destination));
    }

    /// <summary>Gives a text no two destinations share.</summary>
    private static string KeyOf(PdfDestination destination) => string.Create(
        CultureInfo.InvariantCulture,
        $"{destination.Page.Value} {destination.Fit.Value} {destination.Left:R} {destination.Top:R} {destination.Right:R} {destination.Bottom:R} {destination.Zoom?.Value:R}");

    /// <summary>Tells whether a part holds page <paramref name="page"/>, as an object a destination can name.</summary>
    private bool IsHeld(int page) => _holders[page] >= 0 && _document.Pages.Listed()[page].Id.Number > 0;

    /// <summary>A place of the document something leads to, and whether by a name the part that holds it keeps.</summary>
    private readonly record struct Place(PdfDestination Destination, bool IsNamed);

    /// <summary>What one part is written with.</summary>
    /// <param name="targets">Where the links of every part lead.</param>
    /// <param name="created">The destinations created that the part holds.</param>
    /// <param name="fileOf">Gives the name of the file that holds a page, by the page.</param>
    internal sealed class View(CrossPartTargets targets, IReadOnlyList<(PdfString Name, PdfDestination Destination)> created, Func<int, string> fileOf)
    {
        /// <summary>Gets the destinations the other parts' links lead to that this part is to hold, by the names created for them.</summary>
        public IReadOnlyList<(PdfString Name, PdfDestination Destination)> Created => created;

        /// <summary>
        /// Finds where <paramref name="destination"/>, whose page this part does not hold, leads: the action that opens it in the
        /// file of the part that does.
        /// </summary>
        /// <param name="destination">The destination, its value read: a name or an array.</param>
        /// <param name="action">The action, a go-to of another file.</param>
        /// <param name="file">The name of that file.</param>
        /// <returns>Whether it leads to another part.</returns>
        public bool Find(PdfObject destination, [NotNullWhen(true)] out PdfDictionary? action, [NotNullWhen(true)] out string? file)
        {
            action = null;
            file = null;

            if (targets._destinations.Read(destination) is not { } read || !targets.IsHeld(targets._firsts[read.Page.Value]))
            {
                return false;
            }

            var key = targets.NameOf(destination);

            if (key is null && targets._names.TryGetValue(KeyOf(read), out var created))
            {
                key = PdfString.FromText(created);
            }

            if (key is null)
            {
                return false;
            }

            file = fileOf(targets._firsts[read.Page.Value]);
            action = OutlineLayout.GoToRemote(file, key);
            return true;
        }
    }
}
