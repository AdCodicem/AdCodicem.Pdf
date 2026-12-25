using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The outline of a document made of parts (M06, *Destinations and outlines*): each part's items placed as its options say —
/// at the top level, under an item carrying the part's title, or left out —, the items whose destination goes nowhere
/// removed, and every <c>/Count</c> worked out again.
/// </summary>
/// <remarks>
/// <para>
/// <b>The walk.</b> A part's items are read once — for all the parts of a split (<see cref="OutlineIndex"/>) —, before any page is copied, from <c>/First</c> and <c>/Next</c> — never
/// <c>/Parent</c>, <c>/Prev</c> or <c>/Last</c> —, with a stack of its own and a set of the items entered: an outline whose
/// links loop, or that lists an item twice, ends, the item kept where it was met first. Each item is an object of its own,
/// so the walk enters at most as many items as the file has objects, which the reader's index bounds.
/// </para>
/// <para>
/// <b>What stays.</b> An item whose destination lands stays. One whose destination goes nowhere — a page not copied, a named
/// destination its document lacks — stays without a destination while an item below it stays, and is removed otherwise; an
/// item with no destination of its own is removed when every item below it was. Each is reported. The numbers of the items
/// that stay are reserved once every part is read, so that an item links to the next part's without a second pass.
/// </para>
/// <para>
/// <b>What is written.</b> An item keeps its title, its destination as the document written names it, its color
/// (<c>/C</c>) and its style (<c>/F</c>), and is open or closed as its <c>/Count</c>'s sign said; <c>/Count</c> is worked out
/// again from the items that stay. Its structure element (<c>/SE</c>) is kept where the structure merge writes it.
/// </para>
/// </remarks>
internal sealed class OutlineAssembly
{
    private static readonly PdfName A = PdfName.Get("A");
    private static readonly PdfName C = PdfName.Get("C");
    private static readonly PdfName Dest = PdfName.Get("Dest");
    private static readonly PdfName F = PdfName.Get("F");
    private static readonly PdfName Last = PdfName.Get("Last");
    private static readonly PdfName Next = PdfName.Get("Next");
    private static readonly PdfName Prev = PdfName.Get("Prev");
    private static readonly PdfName Se = PdfName.Get("SE");
    private static readonly PdfName Title = PdfName.Get("Title");
    private static readonly PdfName Xyz = PdfName.Get("XYZ");

    /// <summary>The items, each part's in the order its walk met them; the first is the outline's root.</summary>
    private List<Item> _items = [new Item(default, -1)];

    /// <summary>The range of <see cref="_items"/> each part's items fill, by part.</summary>
    private readonly List<(int Start, int End)> _parts = [];

    /// <summary>
    /// The top-level items, with the items below them, of a document given as several parts that a later part of it places, by
    /// that part: each a range of the walk that read them.
    /// </summary>
    private readonly Dictionary<int, List<(List<Item> Walked, int Start, int End)>> _owned = new(SeededComparer.Instance);

    /// <summary>The item of each group of parts met so far (<see cref="UnpackSettings.Groups"/>).</summary>
    private readonly Dictionary<OutlineGroup, int> _groups = new(ReferenceEqualityComparer.Instance);

    private PdfObjectId _root;

    /// <summary>
    /// Gets the page of the document written that the first item the merge makes leads to, one that carries the title of a part
    /// or of a group of parts; null where it makes none. Known once <see cref="Link(CatalogOutput)"/> has run.
    /// </summary>
    public PdfPageIndex? Page { get; private set; }

    /// <summary>Gets the part, as a report names it, whose title that item carries; null for a group's.</summary>
    public int? TitledPart { get; private set; }

    /// <summary>
    /// Reads the outline of <paramref name="part"/>, and decides what of it stays. A document given as several parts
    /// (<paramref name="document"/>, its parts) has its outline read once, at its first part: each top-level item, with the
    /// items below it, goes with the part that holds the first copy of the page it — or the first item below it that lands —
    /// lands on, placed as that part's options say.
    /// </summary>
    /// <param name="part">The part.</param>
    /// <param name="map">The part's destinations.</param>
    /// <param name="output">The output.</param>
    /// <param name="document">The parts of the part's document, counted from 0, in order; null or one for a document given once.</param>
    public void Analyze(in CatalogSource part, DestinationMap map, CatalogOutput output, List<int>? document = null)
    {
        var start = _items.Count;
        var several = document is { Count: > 1 };

        if (several && part.IsOrigin)
        {
            Share(part, map, output, document!);
        }

        if (part.Outline == PdfOutlinePlacement.Drop)
        {
            _ = _owned.Remove(part.Index);
            _parts.Add((start, start));
            return;
        }

        var top = Group(part, output);

        if (part.Outline == PdfOutlinePlacement.Nest)
        {
            top = Add(new Item(default, top) { Title = part.Title ?? string.Empty, FirstPage = part.Pages.Length > 0 ? part.FirstPage : -1, TitledPart = part.Reported });
        }

        if (output.Settings is { OutlineItems: null, Reads: { } reads })
        {
            Take(part, map, output, reads);
            _parts.Add((start, _items.Count));
            return;
        }

        if (output.Settings.OutlineItems is { } items)
        {
            Walk(part.Document, items.Roots, top, map, part.Reported, output, items);
        }
        else if (several)
        {
            Place(part.Index, top);
        }
        else if (part.Catalog.GetDictionary(PdfName.Outlines)?.GetRaw(PdfName.First) is { } first)
        {
            if (first is PdfReference reference)
            {
                Walk(part.Document, First(reference, map), top, map, part.Reported, output);
            }
            else if (first is PdfDictionary)
            {
                ReportDirect(part.Reported, output);
            }
        }

        Decide(start, part.Reported, output);
        _parts.Add((start, _items.Count));
    }

    /// <summary>
    /// Takes in the items a part of a split keeps, and reports those that lose something: what <see cref="Walk"/> and
    /// <see cref="Decide"/> would, the outline walked once for all the parts. Of the items left out, the first are reported, and
    /// the others counted.
    /// </summary>
    private void Take(in CatalogSource part, DestinationMap map, CatalogOutput output, DocumentReads reads)
    {
        var index = reads.Outline ??= Index(part, reads.Destinations!, output);
        output.Entries.AddRange(index.Met);
        var kept = index.Of(map.Shared.Pages.Keys);
        var start = _items.Count;
        var listed = index.Met.Length;
        var left = index.Items.Length - 1 - kept.Count;

        for (int at = 1, next = 0; next < kept.Count || (left > 0 && listed < DocumentReads.MaxListed); at++)
        {
            part.Document.Reader.Monitor.Check();
            var isKept = next < kept.Count && kept[next] == at;

            if (!isKept && (left == 0 || listed == DocumentReads.MaxListed))
            {
                // Every item left out is listed that will be: those between here and the next one kept are passed over.
                at = kept[next] - 1;
                continue;
            }

            var (source, parent, open, hasDestination) = index.Items[at];
            var item = new Item(source, parent == 0 ? 0 : start + kept.BinarySearch(parent))
            {
                Open = open,
                HasDestination = hasDestination,
                Kept = isKept,
            };

            if (hasDestination)
            {
                Lead(item, part.Document.GetObject(source) as PdfDictionary ?? new PdfDictionary(), map);
            }

            if (isKept)
            {
                _ = Add(item);
                next++;
            }
            else
            {
                left--;
                listed++;
            }

            Settle(item, part.Reported, output);
        }

        reads.CountUnlisted(PdfOperationCode.OutlineItemDropped, left + index.Unlisted);
    }

    /// <summary>Walks the outline of a document split, through a map of the whole of it, for all the parts.</summary>
    private OutlineIndex Index(in CatalogSource part, DestinationIndex destinations, CatalogOutput output)
    {
        var walked = new List<Item> { new(default, -1) };
        var reported = output.Entries.Count;

        switch (part.Catalog.GetDictionary(PdfName.Outlines)?.GetRaw(PdfName.First))
        {
            case PdfReference reference:
                var list = part.Document.Pages.Listed();
                var whole = new DestinationMap(part.Document.Reader, list, destinations.Whole, []);
                var held = _items;
                _items = walked;

                try
                {
                    Walk(part.Document, First(reference, whole), 0, whole, part.Reported, output);
                }
                finally
                {
                    _items = held;
                }

                break;
            case PdfDictionary:
                ReportDirect(part.Reported, output);
                break;
        }

        // What the walk reported is each part's to report, the first of it listed.
        var met = output.Entries.GetRange(reported, output.Entries.Count - reported);
        output.Entries.RemoveRange(reported, met.Count);
        var listed = Math.Min(met.Count, DocumentReads.MaxListed);
        var pages = new PageEntries(destinations.Whole.Indexes, part.Document.Pages.Count);
        var items = new OutlineIndex.Item[walked.Count];

        for (var i = 0; i < items.Length; i++)
        {
            var item = walked[i];
            items[i] = new OutlineIndex.Item(item.Source, item.Parent, item.Open, item.HasDestination);

            if (item.HasDestination && item.Landing.Target.Number > 0)
            {
                pages.Add(item.Landing.Target);
            }
            else
            {
                // An item that leads somewhere of its own, or nowhere and has no item below it, stays in every part; any other
                // stays with an item below it alone.
                pages.Add(kept: i > 0 && item.Landing.Fate == DestinationFate.Kept && (item.HasDestination || (item.FirstChild < 0 && !item.LostChildren)));
            }
        }

        return new OutlineIndex(pages, items, [.. met.Take(listed)], met.Count - listed);
    }

    /// <summary>
    /// Walks the outline of a document given as several parts once, through its first part, and gives each top-level item,
    /// with the items below it, to the part of <paramref name="document"/> that holds the first copy of its page, whatever
    /// that part's <see cref="CatalogSource.Outline"/>: one that drops its outline drops the item, though a later part copies
    /// the page again (#976). An item none of whose items lands goes to the document's first part, which reports it as its
    /// placement says — dropped with its outline where that part drops it. The walk runs whatever the parts' placements,
    /// which the first part does not know of the others.
    /// </summary>
    private void Share(in CatalogSource part, DestinationMap map, CatalogOutput output, List<int> document)
    {
        var walked = new List<Item> { new(default, -1) };

        switch (part.Catalog.GetDictionary(PdfName.Outlines)?.GetRaw(PdfName.First))
        {
            case PdfReference reference:
                var held = _items;
                _items = walked;

                try
                {
                    Walk(part.Document, First(reference, map), 0, map, part.Reported, output);
                }
                finally
                {
                    _items = held;
                }

                break;
            case PdfDictionary:
                ReportDirect(part.Reported, output);
                return;
            default:
                return;
        }

        // Each page of the output a part of the document writes, by its part.
        var parts = new Dictionary<PdfObjectId, int>();

        foreach (var p in document)
        {
            var (_, pages, firstPage) = output.Layout[p];

            for (var i = 0; i < pages.Length; i++)
            {
                _ = parts.TryAdd(output.Tree.Page(firstPage + i), p);
            }
        }

        // The walk lists an item before the items below it, and these before its next: a top-level item and the items below it
        // are a range.
        for (var at = 1; at < walked.Count;)
        {
            var end = at + 1;

            while (end < walked.Count && walked[end].Parent != 0)
            {
                end++;
            }

            var owner = part.Index;

            for (var i = at; i < end; i++)
            {
                if (walked[i].HasDestination && walked[i].Landing is { Fate: DestinationFate.Kept, Target.Number: > 0 } landing && parts.TryGetValue(landing.Target, out var holder))
                {
                    owner = holder;
                    break;
                }
            }

            if (!_owned.TryGetValue(owner, out var ranges))
            {
                _owned.Add(owner, ranges = []);
            }

            ranges.Add((walked, at, end));
            at = end;
        }
    }

    /// <summary>Places under <paramref name="top"/> the items of its document <paramref name="part"/> was given, as the walk met them.</summary>
    private void Place(int part, int top)
    {
        if (!_owned.Remove(part, out var ranges))
        {
            return;
        }

        foreach (var (walked, start, end) in ranges)
        {
            var placed = new int[end - start];

            for (var i = start; i < end; i++)
            {
                var item = walked[i];
                placed[i - start] = Add(new Item(item.Source, item.Parent == 0 ? top : placed[item.Parent - start])
                {
                    Open = item.Open,
                    HasDestination = item.HasDestination,
                    LostChildren = item.LostChildren,
                    Landing = item.Landing,
                });
            }
        }
    }

    /// <summary>Links the items that stay to one another, works their counts out and reserves the root, once every part is read.</summary>
    public void Link(CatalogOutput output)
    {
        for (var i = 1; i < _items.Count; i++)
        {
            var item = _items[i];

            if (!item.Kept)
            {
                continue;
            }

            if (Page is null && item.FirstPage >= 0)
            {
                Page = (PdfPageIndex)output.Tree.Position(item.FirstPage);
                TitledPart = item.TitledPart;
            }

            var parent = _items[item.Parent];

            if (parent.KeptLast < 0)
            {
                parent.KeptFirst = i;
            }
            else
            {
                _items[parent.KeptLast].KeptNext = i;
                item.KeptPrev = parent.KeptLast;
            }

            parent.KeptLast = i;
        }

        // Read backward, every item comes after the items below it: its count is whole when its parent adds it.
        for (var i = _items.Count - 1; i >= 1; i--)
        {
            var item = _items[i];

            if (item.Kept)
            {
                _items[item.Parent].Visible += 1 + (item.Open ? item.Visible : 0);
            }
        }

        if (_items[0].KeptFirst >= 0)
        {
            _root = output.Writer.Reserve();
        }
    }

    /// <summary>
    /// The items written between two steps: a few kilobytes, a small part of <see cref="PdfOutputBuffer.Capacity"/>, so that
    /// a deferred writer holds no more of an outline than that.
    /// </summary>
    internal const int ItemsAStep = 64;

    /// <summary>Writes the items of <paramref name="part"/> that stay, through its copier.</summary>
    /// <returns>A step after every <see cref="ItemsAStep"/> items written, where the caller settles and flushes.</returns>
    public IEnumerable<bool> Write(CatalogPart part, CatalogOutput output)
    {
        var (start, end) = _parts[part.Source.Index];
        var map = part.Copier.Destinations!;
        var written = 0;

        for (var i = start; i < end; i++)
        {
            var item = _items[i];

            if (!item.Kept)
            {
                continue;
            }

            Write(part, output, map, item);

            if (++written % ItemsAStep == 0)
            {
                yield return true;
            }
        }
    }

    /// <summary>Writes <paramref name="item"/>, one that stays, through <paramref name="part"/>'s copier.</summary>
    private void Write(in CatalogPart part, CatalogOutput output, DestinationMap map, Item item)
    {
        var source = item.Source.Number > 0 ? part.Copier.Read(item.Source) as PdfDictionary : null;
        var written = new PdfDictionary(11);
        written.Set(Title, item.Title is { } title ? PdfString.FromText(title) : source?.GetRaw(Title) ?? new PdfString(ReadOnlyMemory<byte>.Empty));
        written.Set(PdfName.Parent, PdfObjectCopier.Own(item.Parent == 0 ? _root : _items[item.Parent].Target));
        Link(written, Prev, item.KeptPrev);
        Link(written, Next, item.KeptNext);
        Link(written, PdfName.First, item.KeptFirst);
        Link(written, Last, item.KeptLast);

        if (item.Visible > 0)
        {
            written.Set(PdfName.Count, PdfInteger.Create(item.Open ? item.Visible : -item.Visible));
        }

        if (item.FirstPage >= 0)
        {
            written.Set(Dest, new PdfArray([PdfObjectCopier.Own(output.Tree.Page(item.FirstPage)), Xyz, PdfNull.Instance, PdfNull.Instance, PdfNull.Instance]));
        }
        else if (source is not null && Lands(item, output) && item.Landing is { Fate: DestinationFate.Remote, Written: { } across })
        {
            written.Set(A, source.GetRaw(Dest) is null && source.GetRaw(A) is { } led ? map.Led(led, item.Landing) : across);
        }
        else if (source is not null && Lands(item, output))
        {
            if (source.GetRaw(Dest) is { } dest)
            {
                // Resolved again: the named destinations were given their keys since the walk.
                written.Set(Dest, map.Replacement(dest) ?? dest);
            }
            else if (source.GetRaw(A) is { } action)
            {
                written.Set(A, action);

                if (map.Pieces?.Of(action) is { } piece)
                {
                    var (code, message) = PieceLinks.Told("A bookmark", piece);
                    output.Report(code, message, part.Source.Reported, id: item.Source);
                }
            }
        }

        if (source?.GetRaw(C) is { } color)
        {
            written.Set(C, color);
        }

        if (source?.GetRaw(F) is { } style)
        {
            written.Set(F, style);
        }

        if (source?.GetRaw(Se) is { } element && DestinationMap.Structured(part.Copier, element))
        {
            written.Set(Se, element);
        }

        part.Copier.WriteObject(item.Target, written, part.Buffer);
    }

    /// <summary>Writes the outline's root, once every part's items are written; null where no item stays.</summary>
    public PdfObjectId? WriteRoot(CatalogOutput output)
    {
        var root = _items[0];

        if (root.KeptFirst < 0)
        {
            return null;
        }

        var written = new PdfDictionary(4);
        written.Set(PdfName.Type, PdfName.Outlines);
        written.Set(PdfName.First, PdfObjectCopier.Own(_items[root.KeptFirst].Target));
        written.Set(Last, PdfObjectCopier.Own(_items[root.KeptLast].Target));
        written.Set(PdfName.Count, PdfInteger.Create(root.Visible));
        output.Writer.WriteObject(_root, written, BalancedPageTree.OwnNumbers.Instance, output.ObjectStreams);
        return _root;
    }

    private void Link(PdfDictionary written, PdfName key, int item)
    {
        if (item >= 0)
        {
            written.Set(key, PdfObjectCopier.Own(_items[item].Target));
        }
    }

    /// <summary>Gives the object that holds the outline's first item, alone; none where its chain of references is cut.</summary>
    private static PdfObjectId[] First(PdfReference reference, DestinationMap map)
    {
        var pending = new Stack<(PdfObjectId Id, int Parent)>();
        Push(pending, map.Chain, reference, 0);
        return [.. pending.Select(static held => held.Id)];
    }

    /// <summary>
    /// Walks a part's items down from <paramref name="first"/>, each entered once, and those that follow them; where
    /// <paramref name="own"/> gives the part's own, those it holds alone, and none that follows the first.
    /// </summary>
    private void Walk(PdfDocument document, IReadOnlyList<PdfObjectId> first, int top, DestinationMap map, int? reported, CatalogOutput output, OutlineItems? own = null)
    {
        var visited = new HashSet<PdfObjectId>();
        var counts = new Dictionary<PdfObjectId, bool>();
        var pending = new Stack<(PdfObjectId Id, int Parent)>();

        for (var at = first.Count - 1; at >= 0; at--)
        {
            pending.Push((first[at], top));
        }

        while (pending.TryPop(out var next))
        {
            document.Reader.Monitor.Check();

            if (!visited.Add(next.Id))
            {
                continue;
            }

            var read = document.GetObject(next.Id);

            if (read is not PdfDictionary source)
            {
                // A reference to an object the file lacks is null (ISO 32000-1, 7.3.10): the list ends there. Anything else is
                // an item that is no item, left out with what it leads to: a parent whose first item it was loses its items.
                if (read is not PdfNull)
                {
                    _items[next.Parent].LostChildren = true;
                    output.Report(
                        PdfOperationCode.OutlineItemDropped,
                        "An outline item is no dictionary: it was left out, with the items it leads to.",
                        reported,
                        id: next.Id);
                }

                continue;
            }

            if (own?.Holds(next.Id) == false)
            {
                continue;
            }

            var item = new Item(next.Id, next.Parent) { Open = Opens(source.GetRaw(PdfName.Count), counts, map.Chain) };

            Lead(item, source, map);
            var index = Add(item);

            // The next item is pushed first, so that the items below this one come before it.
            switch (own is null || next.Parent != top ? source.GetRaw(Next) : null)
            {
                case PdfReference sibling:
                    Push(pending, map.Chain, sibling, next.Parent);
                    break;
                case PdfDictionary:
                    ReportDirect(reported, output);
                    break;
            }

            switch (source.GetRaw(PdfName.First))
            {
                case PdfReference child:
                    Push(pending, map.Chain, child, index);
                    break;
                case PdfDictionary:
                    // The items below it are left out: an item with no destination of its own goes with them.
                    item.LostChildren = true;
                    ReportDirect(reported, output);
                    break;
            }
        }
    }

    /// <summary>Gives <paramref name="item"/>, which <paramref name="source"/> holds, where it leads.</summary>
    private static void Lead(Item item, PdfDictionary source, DestinationMap map)
    {
        if (source.GetRaw(Dest) is { } dest)
        {
            item.HasDestination = true;
            item.Landing = map.Resolve(dest);
        }
        else if (source.GetRaw(A) is { } action)
        {
            item.HasDestination = true;
            item.Landing = map.ResolveAction(action);
        }
    }

    /// <summary>
    /// Pushes the item <paramref name="reference"/> reaches, under <paramref name="parent"/>, keyed by the object holding it:
    /// none where its chain of references is cut, which reads as null, as a resolution reads it — the list ends there.
    /// </summary>
    private static void Push(Stack<(PdfObjectId Id, int Parent)> pending, ReferenceChain chain, PdfReference reference, int parent)
    {
        if (chain.Holder(reference) is { } holder)
        {
            pending.Push((holder, parent));
        }
        else
        {
            chain.ReportCut(reference);
        }
    }

    /// <summary>
    /// Gives whether an item whose <c>/Count</c> is <paramref name="count"/> is open: its count positive. One the source holds
    /// as an object of its own is read once, however many items name it (<paramref name="counts"/>).
    /// </summary>
    private static bool Opens(PdfObject? count, Dictionary<PdfObjectId, bool> counts, ReferenceChain chain)
    {
        if (count is not PdfReference reference)
        {
            return count.AsInteger() > 0;
        }

        if (!chain.TryRecall(reference, counts, out var key, out var opens))
        {
            opens = chain.Value(reference, key).AsInteger() > 0;
            ReferenceChain.Remember(reference, counts, key, opens);
        }

        return opens;
    }

    /// <summary>
    /// Reports an item written inside another rather than as an object of its own, which ISO 32000-1 (Table 153) does not
    /// allow: it is left out, with every item it leads to.
    /// </summary>
    private static void ReportDirect(int? reported, CatalogOutput output) =>
        output.Report(
            PdfOperationCode.OutlineItemDropped,
            "An outline item was written inside another, not as an object of its own: it was left out, with the items it leads to.",
            reported);

    /// <summary>
    /// Tells whether <paramref name="item"/> leads somewhere: into the document written, or, for one of the items a split by
    /// bookmark gives the part, into another part's file.
    /// </summary>
    private static bool Lands(Item item, CatalogOutput output) =>
        item.Landing.Fate == DestinationFate.Kept || (item.Landing.Fate == DestinationFate.Remote && output.Settings.OutlineItems is not null);

    /// <summary>Decides which items of a part, from <paramref name="start"/>, stay, reports those that lose something, and reserves their numbers.</summary>
    private void Decide(int start, int? reported, CatalogOutput output)
    {
        for (var i = _items.Count - 1; i >= start; i--)
        {
            var item = _items[i];
            var lands = Lands(item, output);

            item.Kept = item.Source.Number == 0
                ? item.FirstPage >= 0 || item.KeptChild
                : lands ? item.HasDestination || (item.FirstChild < 0 && !item.LostChildren) || item.KeptChild : item.KeptChild;

            if (item.Kept)
            {
                _items[item.Parent].KeptChild = true;
            }
        }

        for (var i = start; i < _items.Count; i++)
        {
            Settle(_items[i], reported, output);
        }
    }

    /// <summary>Reserves the number of <paramref name="item"/> where it stays, and reports it where it loses something.</summary>
    private static void Settle(Item item, int? reported, CatalogOutput output)
    {
        if (item.Kept)
        {
            item.Target = output.Writer.Reserve();
        }

        if (item.Source.Number == 0)
        {
            return;
        }

        var lands = Lands(item, output);

        if (!item.Kept)
        {
            output.Report(
                PdfOperationCode.OutlineItemDropped,
                lands
                    ? "An outline item led to no page of its own, and every item below it was left out: it was left out."
                    : $"An outline item went {DestinationMap.Where(item.Landing)}, and no item below it stays: it was left out.",
                reported,
                id: item.Source);
        }
        else if (!lands)
        {
            output.Report(
                PdfOperationCode.OutlineDestinationRemoved,
                $"An outline item went {DestinationMap.Where(item.Landing)}: it stays, without a destination, for the items below it.",
                reported,
                id: item.Source);
        }
        else if (item.Landing.Fate == DestinationFate.Remote)
        {
            output.Report(
                PdfOperationCode.LinkMadeRemote,
                $"An outline item went {DestinationMap.Where(item.Landing)}: it opens that page in the part '{item.Landing.File}'.",
                reported,
                id: item.Source);
        }
    }

    /// <summary>
    /// Gives the item part <paramref name="part"/>'s outline goes under: the root, or its group's, made with those above it by
    /// the first part they group, at its first page.
    /// </summary>
    private int Group(in CatalogSource part, CatalogOutput output)
    {
        var missing = new Stack<OutlineGroup>();
        var top = 0;

        for (var group = output.Settings.Unpacking?.Groups[part.Index]; group is not null && !_groups.TryGetValue(group, out top); group = group.Parent)
        {
            missing.Push(group);
        }

        while (missing.TryPop(out var group))
        {
            top = Add(new Item(default, top) { Title = group.Title, FirstPage = part.FirstPage });
            _groups.Add(group, top);
        }

        return top;
    }

    /// <summary>Adds <paramref name="item"/> as the last child of its parent, and gives its index.</summary>
    private int Add(Item item)
    {
        var index = _items.Count;
        _items.Add(item);
        var parent = _items[item.Parent];

        if (parent.LastChild < 0)
        {
            parent.FirstChild = index;
        }

        parent.LastChild = index;
        return index;
    }

    /// <summary>An outline item: the root, a part's title item, or an item a part's outline holds.</summary>
    private sealed class Item(PdfObjectId source, int parent)
    {
        /// <summary>Gets the item's object in its part; none for the root and a part's title item.</summary>
        public PdfObjectId Source { get; } = source;

        public int Parent { get; } = parent;

        /// <summary>Gets or sets the title of a part's title item, which the caller gave.</summary>
        public string? Title { get; init; }

        /// <summary>Gets or sets the page a part's title item leads to, by its rank among those the parts give; -1 for none.</summary>
        public int FirstPage { get; init; } = -1;

        /// <summary>Gets the part whose title the item carries, as a report names it; null for another item.</summary>
        public int? TitledPart { get; init; }

        public bool Open { get; init; }

        public bool HasDestination { get; set; }

        /// <summary>Gets or sets whether items below it were left out as no items: written inside it, or no dictionary.</summary>
        public bool LostChildren { get; set; }

        public Landing Landing { get; set; } = new(DestinationFate.Kept);

        public int FirstChild { get; set; } = -1;

        public int LastChild { get; set; } = -1;

        public bool Kept { get; set; }

        public bool KeptChild { get; set; }

        public int KeptFirst { get; set; } = -1;

        public int KeptLast { get; set; } = -1;

        public int KeptPrev { get; set; } = -1;

        public int KeptNext { get; set; } = -1;

        public int Visible { get; set; }

        public PdfObjectId Target { get; set; }
    }
}
