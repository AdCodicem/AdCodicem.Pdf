using System.Globalization;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Asks every owner of a reference to a page a removal took out of the tree to drop it, and reports each drop
/// (<see cref="PdfOperationCode"/>): a named destination, an outline item's destination, the open action, a link on a page
/// that stays, the content of a structure element, a field's widgets, an article's beads.
/// </summary>
/// <remarks>
/// <para>
/// Each structure is walked once. A node, an element, a field or a bead is entered once, by its number, so that a loop or
/// a structure listing an object twice ends. An array owners may share — annotations, a structure element's kids, a field's
/// or a name tree node's kids, a node's names, a value of the parent tree or of the ID tree — is entered once, by the
/// object its chain of references ends at, so that owners sharing one cost what the file holds rather than owners times
/// items (#936, #1007, #1008). A destination or a go-to action that is an object of its own is read and judged once, by the
/// object its chain of references ends at, a name it holds given an id, so that owners sharing one cost what the file holds
/// whatever the name's length; so is a name tree key that is one, an annotation of a page removed and an article
/// <c>/Threads</c> lists. The logical structure is walked from its root, then from the elements
/// its parent tree and its ID tree name that the root does not reach, and up through each element's <c>/P</c> (#1009).
/// Nothing is copied until a reference to drop is found: an object read from the file is read-only (ADR 59), and the one
/// an owner is written in is recorded writable in the change set, with the reference left out.
/// </para>
/// <para>
/// What is dropped is the reference, never the owner where the owner means more than it: an outline item keeps its title
/// and its children, a structure element its other content. A link, a widget, a field whose every widget left, a bead, a
/// named destination, the open action mean nothing without the page, and go.
/// </para>
/// <para>
/// A structure element written directly inside another's <c>/K</c> array, which no writer the corpus holds writes, is
/// walked for the elements below it, but its own content is left: a reader ignores content on a page that is gone.
/// </para>
/// </remarks>
internal sealed class PageReferenceCleaner
{
    private static readonly PdfName A = PdfName.Get("A");
    private static readonly PdfName AcroForm = PdfName.Get("AcroForm");
    private static readonly PdfName CalculationOrder = PdfName.Get("CO");
    private static readonly PdfName D = PdfName.Get("D");
    private static readonly PdfName Dest = PdfName.Get("Dest");
    private static readonly PdfName F = PdfName.Get("F");
    private static readonly PdfName Fields = PdfName.Get("Fields");
    private static readonly PdfName GoTo = PdfName.Get("GoTo");
    private static readonly PdfName K = PdfName.Get("K");
    private static readonly PdfName Limits = PdfName.Get("Limits");
    private static readonly PdfName Link = PdfName.Get("Link");
    private static readonly PdfName MarkedContentReference = PdfName.Get("MCR");
    private static readonly PdfName Next = PdfName.Get("Next");
    private static readonly PdfName ObjectReference = PdfName.Get("OBJR");
    private static readonly PdfName Obj = PdfName.Get("Obj");
    private static readonly PdfName OpenAction = PdfName.Get("OpenAction");
    private static readonly PdfName P = PdfName.Get("P");
    private static readonly PdfName ParentTree = PdfName.Get("ParentTree");
    private static readonly PdfName Pg = PdfName.Get("Pg");
    private static readonly PdfName Previous = PdfName.Get("V");
    private static readonly PdfName S = PdfName.Get("S");
    private static readonly PdfName StructElem = PdfName.Get("StructElem");
    private static readonly PdfName T = PdfName.Get("T");
    private static readonly PdfName Threads = PdfName.Get("Threads");
    private static readonly PdfName Widget = PdfName.Get("Widget");

    /// <summary>What <see cref="StructureWalk"/> gives for a reference to a link removed, which lies on no page removed.</summary>
    private const int LinkRemoved = -1;

    private readonly PdfDocument _document;
    private readonly PageList _list;
    private readonly Dictionary<int, int> _removed;
    private readonly int[] _order;

    /// <summary>
    /// The named destinations removed, by the id of their name (<see cref="_names"/>), with the index before the removal of
    /// the page each named.
    /// </summary>
    private readonly Dictionary<int, int> _lostNames = new(SeededComparer.Instance);

    /// <summary>
    /// An id for each name a destination removed or a destination held once gives — a name as its slash and its text, a
    /// string as its bytes in hex, so that the two never meet —, so that a destination many owners share looks its name up
    /// at a cost its length does not set.
    /// </summary>
    private readonly Dictionary<string, int> _names = new(StringComparer.Ordinal);
    private readonly HashSet<int> _lostAnnotations = new(SeededComparer.Instance);

    /// <summary>Each annotation a page removed lists, with the index before the removal of the first such page.</summary>
    private readonly Dictionary<PdfObjectId, int> _annotationPages = [];

    /// <summary>The widgets among <see cref="_annotationPages"/>, by number, as a field's <c>/Kids</c> names them.</summary>
    private readonly HashSet<int> _widgets = new(SeededComparer.Instance);

    /// <summary>The annotations a page removed and a page that stays both list, which the page that stays still shows.</summary>
    private readonly HashSet<PdfObjectId> _shown = [];

    /// <summary>The ends of the chains of references that name destinations, actions and the names owners hold.</summary>
    private readonly ChainEnds _targetEnds = new();

    /// <summary>
    /// Each name that is an object of its own an owner holds — a <c>/Type</c>, <c>/Subtype</c> or <c>/S</c>, which no producer
    /// writes so, but which many owners may share —, by the object its chain of references ends at: read once.
    /// </summary>
    private readonly Dictionary<PdfObjectId, PdfName?> _heldNames = [];

    /// <summary>
    /// What each destination that is an object of its own holds, by the object its chain of references ends at: read once,
    /// however many owners name it, through whatever chains.
    /// </summary>
    private readonly Dictionary<PdfObjectId, Destination> _destinations = [];

    /// <summary>
    /// The objects a destination dictionary's <c>/D</c> names that are no explicit destination, by the object their chain of
    /// references ends at: such a <c>/D</c> names no page, and is not read again.
    /// </summary>
    private readonly HashSet<PdfObjectId> _noExplicit = [];

    /// <summary>
    /// What the destination of each go-to action that is an object of its own holds, nothing for another action, by the object
    /// its chain of references ends at: read and judged once.
    /// </summary>
    private readonly Dictionary<PdfObjectId, Destination> _actions = [];

    /// <summary>
    /// Initializes a cleaner for the pages <paramref name="removed"/> names — each page's object number, and its index before
    /// the removal —, <paramref name="list"/> holding the pages that stay.
    /// </summary>
    public PageReferenceCleaner(PdfDocument document, PageList list, Dictionary<int, int> removed)
    {
        _document = document;
        _list = list;
        _removed = removed;
        _order = [.. removed.Values];
        Array.Sort(_order);
    }

    /// <summary>A place an owner is written: an object, and the keys of the dictionaries written directly in it.</summary>
    private readonly record struct Place(PdfObjectId Holder, PdfName[] Path)
    {
        public Place Below(PdfName key, PdfObject? raw) =>
            raw is PdfReference reference ? new Place(reference.Id, []) : new Place(Holder, [.. Path, key]);
    }

    /// <summary>Drops every reference to the removed pages, and reports each drop.</summary>
    public void Clean()
    {
        if (_removed.Count == 0 || _document.Trailer.GetRaw(PdfName.Root) is not PdfReference { Id: var root } ||
            _document.GetObject(root) is not PdfDictionary catalog)
        {
            return;
        }

        var catalogPlace = new Place(root, []);
        NamedDestinations(catalog, catalogPlace);
        Outline(catalog);
        OpenActionOf(catalog, root);
        RemovedAnnotations();
        Links();
        Structure(catalog);
        FormFields(catalog, catalogPlace);
        ArticleThreads(catalog, catalogPlace);
    }

    // ---- Named destinations ----

    private void NamedDestinations(PdfDictionary catalog, Place catalogPlace)
    {
        // The /Dests dictionary of PDF 1.1: a name for each destination.
        var destsRaw = catalog.GetRaw(PdfName.Dests);

        if (destsRaw.AsDictionary() is { } dests)
        {
            var place = catalogPlace.Below(PdfName.Dests, destsRaw);
            List<PdfName>? lost = null;

            foreach (var (key, value) in dests)
            {
                if (Target(value) is { } page)
                {
                    (lost ??= []).Add(key);
                    _lostNames[NameId("/" + key.Value)] = page;
                    Report(PdfOperationCode.NamedDestinationRemoved, $"Named destination /{key.Value} pointed at a page removed.", page, value);
                }
            }

            if (lost is not null)
            {
                Edit(place, dictionary =>
                {
                    foreach (var key in lost)
                    {
                        dictionary.Remove(key);
                    }
                });
            }
        }

        // The name tree of /Names /Dests.
        var namesRaw = catalog.GetRaw(PdfName.Names);

        if (namesRaw.AsDictionary() is { } names && names.GetRaw(PdfName.Dests) is { } treeRaw && treeRaw.AsDictionary() is not null)
        {
            NameTree(catalogPlace.Below(PdfName.Names, namesRaw).Below(PdfName.Dests, treeRaw));
        }

    }

    /// <summary>
    /// Takes the destinations to a page removed out of the name tree at <paramref name="rootPlace"/>. Each node is entered
    /// once, by number, and a <c>/Kids</c> or <c>/Names</c> array that is an object of its own once, under the node that names
    /// it first, by the object its chain of references ends at (#1008): nodes that share one cost what the file holds.
    /// </summary>
    private void NameTree(Place rootPlace)
    {
        var visited = new HashSet<int>(SeededComparer.Instance);
        var ends = new ChainEnds();
        var arrays = new HashSet<PdfObjectId>();

        // Whether each key that is an object of its own was a string, read and reported once however many pairs name it.
        var keys = new Dictionary<PdfObjectId, bool>();
        var pending = new Stack<Place>();
        pending.Push(rootPlace);

        while (pending.Count > 0)
        {
            var place = pending.Pop();

            if (place.Path.Length == 0 && !visited.Add(place.Holder.Number))
            {
                continue;
            }

            if (Read(place) is not { } node)
            {
                continue;
            }

            var kidsRaw = node.GetRaw(PdfName.Kids);

            if ((kidsRaw is not PdfReference sharedKids || arrays.Add(ends.Of(sharedKids))) && kidsRaw.AsArray() is { } kids)
            {
                for (var at = 0; at < kids.Count; at++)
                {
                    // A kid of a name tree is an indirect object (ISO 32000-1, 7.9.6): one written directly has no place an
                    // edit could name, and is left.
                    if (kids[at] is PdfReference kid)
                    {
                        pending.Push(new Place(kid.Id, []));
                    }
                }
            }

            // An array of its own is edited where its chain of references ends; one written in the node, in the node.
            var namesRaw = node.GetRaw(PdfName.Names);
            var namesPlace = place.Below(PdfName.Names, namesRaw);

            if (namesRaw is PdfReference sharedNames)
            {
                var end = ends.Of(sharedNames);

                if (!arrays.Add(end))
                {
                    continue;
                }

                namesPlace = new Place(end, []);
            }

            if (namesRaw.AsArray() is not { } pairs)
            {
                continue;
            }

            List<int>? lost = null;

            for (var at = 0; at + 1 < pairs.Count; at += 2)
            {
                if (Target(pairs[at + 1]) is not { } page)
                {
                    continue;
                }

                // A key many pairs name, which no valid tree writes, keeps the page of the first, as a search finds it, and is
                // reported once: the pairs that name it again go with it.
                if (pairs[at] is PdfReference named && keys.TryGetValue(ends.Of(named), out var wasString))
                {
                    if (wasString)
                    {
                        (lost ??= []).Add(at);
                    }

                    continue;
                }

                var key = pairs[at].Resolve() as PdfString;

                if (pairs[at] is PdfReference read)
                {
                    keys.Add(ends.Of(read), key is not null);
                }

                if (key is not null)
                {
                    (lost ??= []).Add(at);
                    _ = _lostNames.TryAdd(NameId(Key(key)), page);
                    Report(PdfOperationCode.NamedDestinationRemoved, $"Named destination ({key.ToText()}) pointed at a page removed.", page, pairs[at + 1]);
                }
            }

            if (lost is not null)
            {
                var both = new List<int>(lost.Count * 2);

                foreach (var at in lost)
                {
                    both.Add(at);
                    both.Add(at + 1);
                }

                EditArray(namesPlace, PdfName.Names, array => RemoveAll(array, both));
                Edit(place, Relimit);
            }
        }
    }

    /// <summary>
    /// Writes the <c>/Limits</c> of a leaf again from the keys it still holds. An emptied leaf keeps the limits it had: a
    /// reader's search reads them on every kid it probes (ISO 32000-1, table 36, asks them of every leaf), and finds no key
    /// in the leaf.
    /// </summary>
    private static void Relimit(PdfDictionary leaf)
    {
        if (!leaf.ContainsKey(Limits))
        {
            return;
        }

        if (leaf.GetRaw(PdfName.Names).AsArray() is { Count: >= 2 } pairs)
        {
            leaf.Set(Limits, new PdfArray([pairs[0], pairs[pairs.Count - 2 - (pairs.Count % 2)]]));
        }
    }

    // ---- Outline ----

    private void Outline(PdfDictionary catalog)
    {
        if (catalog.GetDictionary(PdfName.Outlines) is not { } outlines || outlines.GetRaw(PdfName.First) is not PdfReference first)
        {
            return;
        }

        var visited = new HashSet<int>(SeededComparer.Instance);
        var pending = new Stack<PdfObjectId>();
        pending.Push(first.Id);

        while (pending.Count > 0)
        {
            var id = pending.Pop();

            if (!visited.Add(id.Number) || _document.GetObject(id) is not PdfDictionary item)
            {
                continue;
            }

            if (item.GetRaw(Next) is PdfReference next)
            {
                pending.Push(next.Id);
            }

            if (item.GetRaw(PdfName.First) is PdfReference child)
            {
                pending.Push(child.Id);
            }

            var page = Target(item.GetRaw(Dest)) ?? ActionTarget(item.GetRaw(A));

            if (page is { } index)
            {
                Edit(new Place(id, []), dictionary =>
                {
                    dictionary.Remove(Dest);
                    dictionary.Remove(A);
                });
                Report(PdfOperationCode.OutlineDestinationRemoved, "An outline item pointed at a page removed: it stays, without a destination.", id, index);
            }
        }
    }

    // ---- Open action ----

    private void OpenActionOf(PdfDictionary catalog, PdfObjectId root)
    {
        var raw = catalog.GetRaw(OpenAction);
        var page = raw?.Resolve() is PdfArray ? Target(raw) : ActionTarget(raw);

        if (page is { } index)
        {
            Edit(new Place(root, []), dictionary => dictionary.Remove(OpenAction));
            Report(PdfOperationCode.OpenActionRemoved, "The document opened at a page removed: it opens at its first page.", index, raw);
        }
    }

    // ---- Links on the pages that stay ----

    /// <summary>
    /// Takes out of the <c>/Annots</c> of each page that stays the links to a page removed, each array once however many pages
    /// name it — directly or through a chain of references, keyed by the object the chain ends at —, and each annotation an
    /// array refers to judged once, however many arrays name it (#936): pages that share one array of many annotations, which
    /// no valid file writes, cost what the file holds rather than pages times annotations.
    /// </summary>
    private void Links()
    {
        var ends = new ChainEnds();
        var arrays = new HashSet<PdfObjectId>();
        var judged = new Dictionary<PdfObjectId, bool>();
        var skipped = 0;

        for (var index = 0; index < _list.Count; index++)
        {
            var slot = _list[index];

            if (_document.GetObject(slot.Id) is not PdfDictionary page || page.GetRaw(PdfName.Annots) is not { } annotsRaw)
            {
                continue;
            }

            // An array of its own is edited where its chain of references ends; one written in the page, in the page.
            Place place;

            if (annotsRaw is PdfReference arrayReference)
            {
                var end = ends.Of(arrayReference);

                if (!arrays.Add(end))
                {
                    continue;
                }

                place = new Place(end, []);
            }
            else
            {
                place = new Place(slot.Id, [PdfName.Annots]);
            }

            if (annotsRaw.AsArray() is not { } annots)
            {
                continue;
            }

            List<int>? lost = null;

            for (var at = 0; at < annots.Count; at++)
            {
                if (annots[at] is PdfReference listed && _annotationPages.Remove(listed.Id))
                {
                    // An annotation a page that stays lists too, which no valid file writes, is still shown: its field keeps
                    // it, and its object reference stays, whatever page that names.
                    _ = _widgets.Remove(listed.Id.Number);
                    _ = _shown.Add(listed.Id);
                }

                if (IsLostLink(annots[at], ends, judged))
                {
                    (lost ??= []).Add(at);
                    Report(PdfOperationCode.LinkRemoved, "A link pointed at a page removed.", Before(index, ref skipped), annots[at]);

                    if (annots[at] is PdfReference annotationReference)
                    {
                        _lostAnnotations.Add(annotationReference.Id.Number);
                    }
                }
            }

            if (lost is not null)
            {
                EditArray(place, PdfName.Annots, array => RemoveAll(array, lost));
            }
        }
    }

    /// <summary>
    /// Determines whether <paramref name="item"/> of an <c>/Annots</c> array is a link to a page removed, judging an
    /// annotation referred to once, by the object its chain of references ends at.
    /// </summary>
    private bool IsLostLink(PdfObject item, ChainEnds ends, Dictionary<PdfObjectId, bool> judged)
    {
        if (item is not PdfReference reference)
        {
            return PointsAtRemoved(item);
        }

        var end = ends.Of(reference);

        if (!judged.TryGetValue(end, out var lost))
        {
            lost = PointsAtRemoved(item);
            judged.Add(end, lost);
        }

        return lost;
    }

    /// <summary>Determines whether <paramref name="value"/> is a link to a page removed.</summary>
    private bool PointsAtRemoved(PdfObject value) =>
        value.AsDictionary() is { } annotation && NameIn(annotation, PdfName.Subtype) == Link &&
        (Target(annotation.GetRaw(Dest)) ?? ActionTarget(annotation.GetRaw(A))) is not null;

    // ---- Logical structure ----

    /// <summary>
    /// Takes out of the logical structure the content that lay on a page removed and the references to its annotations or to
    /// a link removed: the tree from its root, then the elements its parent tree and its ID tree name that the root does not
    /// reach (#1009) — as LiveCycle writes a widget's <c>Form</c> element, named by no element —, each element's parent
    /// through <c>/P</c> walked as well, so that an element a rewrite keeps through those does not name them still.
    /// </summary>
    private void Structure(PdfDictionary catalog)
    {
        if (catalog.GetRaw(PdfName.StructTreeRoot) is not PdfReference rootReference)
        {
            return;
        }

        var walk = new StructureWalk(this);
        walk.Enter(rootReference);

        if (rootReference.Resolve() is PdfDictionary root)
        {
            walk.Detached(root);
        }

        walk.Report();
    }

    /// <summary>
    /// A walk of the logical structure, down through <c>/K</c> and up through <c>/P</c>. It knows an indirect element, a
    /// piece of content and a <c>/K</c> array that is an object of its own by the object its chain of references ends at
    /// (#1007, #1008). It enters each element once, read once from the first <c>/K</c> that lists it however many list it
    /// before it is walked, and each array once, under the element that names it first: an element written directly in
    /// such an array is walked once, and an array many elements share, or one an element in it names again, costs what the
    /// file holds. An element that names an array another named first, which no valid file writes, has no kids here: the
    /// array is judged once, by the page of the element that named it first. A piece of content is told once, and an object
    /// a <c>/P</c> or a tree names that is no element refused once, unread again however many name them.
    /// </summary>
    private sealed class StructureWalk(PageReferenceCleaner cleaner)
    {
        /// <summary>What <see cref="Own"/> gives for content that lies on no page removed.</summary>
        private const int NoPage = int.MinValue;

        /// <summary>What <see cref="Own"/> gives for content on the page of the element that lists it.</summary>
        private const int OnElementPage = int.MinValue + 1;

        private static readonly PdfName IdTree = PdfName.Get("IDTree");

        private readonly Dictionary<int, int> _counts = new(SeededComparer.Instance);
        private readonly HashSet<int> _visited = new(SeededComparer.Instance);
        private readonly ChainEnds _ends = new();
        private readonly HashSet<PdfObjectId> _arrays = [];

        /// <summary>The ends of the chains a <c>/K</c> names that hold no array, so that a shared one is not read again.</summary>
        private readonly HashSet<PdfObjectId> _single = [];

        /// <summary>What each piece of content an object of its own holds was told, by the reference that names it.</summary>
        private readonly Dictionary<PdfObjectId, int> _told = [];

        /// <summary>The objects a <c>/P</c> or a tree named that are no element, nor a structure root, by number.</summary>
        private readonly HashSet<int> _refused = new(SeededComparer.Instance);

        /// <summary>The elements a <c>/K</c> listed, pushed to be walked, by number: one listed again is not read again.</summary>
        private readonly HashSet<int> _queued = new(SeededComparer.Instance);

        /// <summary>
        /// The arrays a <c>/K</c> listed as an item, which ISO 32000 does not let it, and which hold no content there: not read
        /// again as items, though an element whose <c>/K</c> names one walks it.
        /// </summary>
        private readonly HashSet<PdfObjectId> _listed = [];

        /// <summary>
        /// The elements to enter: one written directly in another, by its holder; an indirect one by its number, checked to be
        /// an element or a structure root first when <c>Named</c> — one a <c>/P</c> or a tree names, rather than a <c>/K</c>.
        /// </summary>
        private readonly Stack<(PdfObjectId Holder, PdfDictionary? Direct, bool Named)> _pending = new();

        /// <summary>The values of the trees that are objects of their own, read once, by the object their chain ends at.</summary>
        private readonly HashSet<PdfObjectId> _values = [];

        /// <summary>
        /// Walks the element, or root, <paramref name="reference"/> names, by the object its chain ends at, and every element it
        /// leads to not walked yet.
        /// </summary>
        public void Enter(PdfReference reference)
        {
            _pending.Push((_ends.Of(reference), null, false));
            Drain();
        }

        /// <summary>Walks the elements the parent tree and the ID tree of <paramref name="root"/> name that no walk entered.</summary>
        public void Detached(PdfDictionary root)
        {
            var entries = new ParentTreeEntries(this);
            NumberTree.Read(root.GetRaw(ParentTree), ref entries);

            // As the parent tree's walk above, this one reports nothing it leaves out: both trees only add the elements the
            // root's walk did not reach.
            foreach (var (_, value) in NameTreeReader.Read(cleaner._document, root.GetRaw(IdTree), out _))
            {
                Entry(value);
            }

            Drain();
        }

        /// <summary>Lists the elements one value of a tree names, to be walked.</summary>
        public void Entry(PdfObject value)
        {
            var resolved = value;

            if (value is PdfReference reference)
            {
                // An array of elements many keys share, or an element many keys name, is read once.
                if (!_values.Add(_ends.Of(reference)))
                {
                    return;
                }

                resolved = reference.Resolve();
            }

            if (resolved is not PdfArray items)
            {
                Name(value);
                return;
            }

            for (var at = 0; at < items.Count; at++)
            {
                Name(items[at]);
            }
        }

        /// <summary>Reports the content dropped, one entry per page removed, and one for the links removed.</summary>
        public void Report()
        {
            foreach (var (page, count) in _counts)
            {
                var message = page >= 0
                    ? string.Create(CultureInfo.InvariantCulture, $"{count} content item(s) of the logical structure lay on a page removed.")
                    : string.Create(CultureInfo.InvariantCulture, $"{count} reference(s) of the logical structure named links removed.");
                cleaner.Report(PdfOperationCode.StructureContentRemoved, message, page: page >= 0 ? page : null);
            }
        }

        /// <summary>
        /// Pushes the element <paramref name="item"/> names, by the object its chain of references ends at, unless it was
        /// entered or refused already.
        /// </summary>
        private void Name(PdfObject? item)
        {
            if (item is PdfReference reference && _ends.Of(reference) is var id && !_visited.Contains(id.Number) &&
                !_refused.Contains(id.Number))
            {
                _pending.Push((id, null, true));
            }
        }

        private void Drain()
        {
            while (_pending.TryPop(out var item))
            {
                var (holder, direct, named) = item;

                if (direct is null && (_visited.Contains(holder.Number) || (named && _refused.Contains(holder.Number))))
                {
                    continue;
                }

                if ((direct ?? cleaner._document.GetObject(holder) as PdfDictionary) is not { } element)
                {
                    // Refused once, so that the many owners whose /P or tree names it do not read it again.
                    if (named)
                    {
                        _ = _refused.Add(holder.Number);
                    }

                    continue;
                }

                // An object a /P or a tree names that is no element, nor a root, which a rewrite keeps or not as its other
                // owners decide, is left: walking it as an element would edit what is no structure.
                if (named && cleaner.NameIn(element, PdfName.Type) is var type &&
                    !(type is null ? element.ContainsKey(S) : type == StructElem) && type != PdfName.StructTreeRoot)
                {
                    _ = _refused.Add(holder.Number);
                    continue;
                }

                if (direct is null)
                {
                    _ = _visited.Add(holder.Number);
                }

                // The parent, which a rewrite keeps through /P, though its /K may not list this element.
                Name(element.GetRaw(P));
                Clean(holder, direct, element);
            }
        }

        private void Clean(PdfObjectId holder, PdfDictionary? direct, PdfDictionary element)
        {
            var elementPage = element.GetRaw(Pg) is PdfReference pg && cleaner._removed.TryGetValue(pg.Id.Number, out var gone) ? gone : (int?)null;
            var kRaw = element.GetRaw(K);
            var kids = kRaw;
            PdfObjectId? array = null;

            // An element walked or listed, or content told, is known by the object its chain ends at: only an array of kids is
            // read here.
            if (kRaw is PdfReference kReference && _ends.Of(kReference) is var end && !_visited.Contains(end.Number) &&
                !_queued.Contains(end.Number) && !_told.ContainsKey(end))
            {
                kids = _arrays.Contains(end) ? null : _single.Contains(end) ? kRaw : kReference.Resolve();

                if (kids is PdfArray)
                {
                    _ = _arrays.Add(end);
                    array = end;
                }
                else if (kids is not null)
                {
                    _ = _single.Add(end);
                    kids = kRaw;
                }
            }

            List<int>? lost = null;
            List<int>? pages = null;
            var dropAll = false;

            switch (kids)
            {
                case PdfArray items:
                    for (var at = 0; at < items.Count; at++)
                    {
                        if (Content(items[at], elementPage, holder) is { } page)
                        {
                            (lost ??= []).Add(at);
                            (pages ??= []).Add(page);
                        }
                    }

                    break;
                case not null:
                    if (Content(kRaw!, elementPage, holder) is { } only)
                    {
                        dropAll = true;
                        pages = [only];
                    }

                    break;
            }

            // An element written directly in another's /K has no place an edit names: its content is left, and not counted.
            if (direct is not null || (lost is null && !dropAll && elementPage is null))
            {
                return;
            }

            if (lost is not null && array is { } arrayId)
            {
                _ = cleaner.EditArray(new Place(arrayId, []), items => RemoveAll(items, lost));
            }

            cleaner.Edit(new Place(holder, []), dictionary =>
            {
                if (dropAll)
                {
                    dictionary.Remove(K);
                }
                else if (lost is not null && dictionary.GetRaw(K) is PdfArray items)
                {
                    RemoveAll(items, lost);
                }

                if (elementPage is not null)
                {
                    dictionary.Remove(Pg);
                }
            });

            foreach (var page in pages ?? [])
            {
                _counts[page] = _counts.GetValueOrDefault(page) + 1;
            }
        }

        /// <summary>
        /// Gives the page removed that content item <paramref name="item"/> of a structure element lies on, or null; an element
        /// below is pushed to be walked.
        /// </summary>
        private int? Content(PdfObject item, int? elementPage, PdfObjectId holder)
        {
            int told;
            var end = default(PdfObjectId);

            if (item is PdfReference reference)
            {
                // Known by the object its chain ends at: an element walked or listed already, or content told, is not read again.
                end = _ends.Of(reference);

                if (_visited.Contains(end.Number) || _queued.Contains(end.Number) || _listed.Contains(end))
                {
                    return null;
                }

                if (_told.TryGetValue(end, out told))
                {
                    return Place(told, elementPage);
                }
            }

            switch (item.Resolve())
            {
                case PdfInteger:
                    // A marked-content identifier, on the element's page.
                    told = OnElementPage;
                    break;
                case PdfDictionary dictionary when cleaner.NameIn(dictionary, PdfName.Type) is { } type &&
                                                    (type == MarkedContentReference || type == ObjectReference):
                    told = Own(dictionary);
                    break;
                case PdfDictionary when item is PdfReference:
                    _ = _queued.Add(end.Number);
                    _pending.Push((end, null, false));
                    return null;
                case PdfDictionary dictionary:
                    _pending.Push((holder, dictionary, false));
                    return null;
                case PdfArray when item is PdfReference:
                    _ = _listed.Add(end);
                    return null;
                default:
                    told = NoPage;
                    break;
            }

            if (item is PdfReference)
            {
                _told.Add(end, told);
            }

            return Place(told, elementPage);
        }

        /// <summary>
        /// Gives where a marked-content or object reference places its content: the page removed it lies on, the links removed,
        /// none removed, or the page of the element that lists it.
        /// </summary>
        private int Own(PdfDictionary reference)
        {
            if (cleaner.NameIn(reference, PdfName.Type) == ObjectReference && reference.GetRaw(Obj) is PdfReference target)
            {
                if (cleaner._lostAnnotations.Contains(target.Id.Number))
                {
                    // A link a page that stays held, removed for pointing at a page removed.
                    return LinkRemoved;
                }

                if (cleaner._annotationPages.TryGetValue(target.Id, out var on))
                {
                    // An annotation of a page removed, whatever page the reference names (#1009).
                    return on;
                }

                if (cleaner._shown.Contains(target.Id))
                {
                    // An annotation a page that stays lists too, still shown there.
                    return NoPage;
                }
            }

            return reference.GetRaw(Pg) is PdfReference pg
                ? cleaner._removed.TryGetValue(pg.Id.Number, out var page) ? page : NoPage
                : OnElementPage;
        }

        private static int? Place(int told, int? elementPage) => told switch
        {
            OnElementPage => elementPage,
            NoPage => null,
            _ => told,
        };
    }

    /// <summary>Hands the values of a parent tree to the walk.</summary>
    private readonly struct ParentTreeEntries(StructureWalk walk) : NumberTree.IVisitor
    {
        public bool Visit(long key, PdfObject value)
        {
            walk.Entry(value);
            return true;
        }
    }

    // ---- Annotations of the pages removed ----

    /// <summary>
    /// Notes each annotation the pages removed list, and which are widgets: an array they share is read once, and an
    /// annotation they name once, however many name it (#936).
    /// </summary>
    private void RemovedAnnotations()
    {
        var ends = new ChainEnds();
        var arrays = new HashSet<PdfObjectId>();

        // Whether each annotation, by the object its chain of references ends at, is a widget: read once.
        var widgets = new Dictionary<PdfObjectId, bool>();

        foreach (var (number, index) in _removed)
        {
            if (_document.GetObject(number) is not PdfDictionary page || page.GetRaw(PdfName.Annots) is not { } annotsRaw ||
                (annotsRaw is PdfReference array && !arrays.Add(ends.Of(array))) || annotsRaw.AsArray() is not { } annots)
            {
                continue;
            }

            for (var at = 0; at < annots.Count; at++)
            {
                if (annots[at] is not PdfReference reference || !_annotationPages.TryAdd(reference.Id, index))
                {
                    continue;
                }

                var end = ends.Of(reference);

                if (!widgets.TryGetValue(end, out var widget))
                {
                    widget = reference.Resolve() is PdfDictionary annotation && NameIn(annotation, PdfName.Subtype) == Widget;
                    widgets.Add(end, widget);
                }

                if (widget)
                {
                    _widgets.Add(reference.Id.Number);
                }
            }
        }
    }

    // ---- Fields and widgets ----

    /// <summary>
    /// Takes the widgets of the pages removed out of their fields, and a field all of whose widgets went out of its parent's.
    /// A <c>/Kids</c> array that is an object of its own is walked once, under the field that names it first, and judged
    /// once, by the object its chain of references ends at (#1008): fields that share one, which no valid file writes, cost
    /// what the file holds, and each goes when every kid in it went.
    /// </summary>
    private void FormFields(PdfDictionary catalog, Place catalogPlace)
    {
        var gone = _widgets;
        var formRaw = catalog.GetRaw(AcroForm);

        if (gone.Count == 0 || formRaw.AsDictionary() is not { } form || form.GetRaw(Fields) is not { } fieldsRaw ||
            fieldsRaw.AsArray() is not { } fields)
        {
            return;
        }

        // Fields in the order a walk finishes them: each comes after every field below it, one two fields list too, so that
        // what went below a field is known when the field is judged.
        var order = new List<PdfObjectId>();
        var visited = new HashSet<int>(SeededComparer.Instance);
        var ends = new ChainEnds();

        // Each /Kids array of its own, with the field that walked it: the first that names it.
        var walkedBy = new Dictionary<PdfObjectId, PdfObjectId>();
        var pending = new Stack<(PdfObjectId Id, bool Finished)>();
        Push(fields, pending);

        while (pending.TryPop(out var item))
        {
            if (item.Finished)
            {
                order.Add(item.Id);
                continue;
            }

            if (!visited.Add(item.Id.Number) || _document.GetObject(item.Id) is not PdfDictionary field)
            {
                continue;
            }

            pending.Push((item.Id, true));

            if (field.GetRaw(PdfName.Kids) is { } kidsRaw && (kidsRaw is not PdfReference shared || walkedBy.TryAdd(ends.Of(shared), item.Id)) &&
                kidsRaw.AsArray() is { } kids)
            {
                Push(kids, pending);
            }
        }

        // Whether every kid of a /Kids array of its own went, once it is judged.
        var judged = new Dictionary<PdfObjectId, bool>();

        foreach (var id in order)
        {
            var field = (PdfDictionary)_document.GetObject(id);
            var kidsRaw = field.GetRaw(PdfName.Kids);
            var went = gone.Contains(id.Number);

            if (went)
            {
                Report(
                    field.ContainsKey(T) ? PdfOperationCode.FieldRemoved : PdfOperationCode.WidgetRemoved,
                    "A widget lay on a page removed.",
                    id,
                    PageOf(field));
            }

            // An array of its own is edited where its chain of references ends; one written in the field, in the field, and
            // goes with it if it went.
            var place = new Place(id, [PdfName.Kids]);

            if (kidsRaw is PdfReference shared)
            {
                var end = ends.Of(shared);

                if (judged.TryGetValue(end, out var emptied))
                {
                    if (emptied && !went)
                    {
                        gone.Add(id.Number);
                        Report(PdfOperationCode.FieldRemoved, "Every widget of a field lay on pages removed.", id);
                    }

                    continue;
                }

                // A field below the one that walked the array, which names it again in a loop, finishes first: the array is
                // judged by the field that walked it, once every kid in it is, though that field went, for the others.
                if (walkedBy[end] != id)
                {
                    continue;
                }

                place = new Place(end, []);
                judged.Add(end, false);
            }
            else if (went)
            {
                continue;
            }

            if (kidsRaw.AsArray() is not { Count: > 0 } kids || Lost(kids, gone) is not { } lost)
            {
                continue;
            }

            if (lost.Count == kids.Count)
            {
                if (place.Path.Length == 0)
                {
                    judged[place.Holder] = true;
                }

                if (!went)
                {
                    gone.Add(id.Number);
                    Report(PdfOperationCode.FieldRemoved, "Every widget of a field lay on pages removed.", id);
                }
            }
            else
            {
                EditArray(place, PdfName.Kids, array => RemoveGone(array, gone));
            }
        }

        // What goes is found in the array as each edit takes it: an array also some field's kids may have been edited since.
        var formPlace = catalogPlace.Below(AcroForm, formRaw);

        if (Lost(fields, gone) is not null)
        {
            EditArray(formPlace.Below(Fields, fieldsRaw), Fields, array => RemoveGone(array, gone));
        }

        if (form.GetRaw(CalculationOrder) is { } orderRaw && orderRaw.AsArray() is { } calculation && Lost(calculation, gone) is not null)
        {
            EditArray(formPlace.Below(CalculationOrder, orderRaw), CalculationOrder, array => RemoveGone(array, gone));
        }
    }

    private static void Push(PdfArray kids, Stack<(PdfObjectId, bool)> pending)
    {
        for (var at = kids.Count - 1; at >= 0; at--)
        {
            if (kids[at] is PdfReference reference)
            {
                pending.Push((reference.Id, false));
            }
        }
    }

    private static List<int>? Lost(PdfArray array, HashSet<int> gone)
    {
        List<int>? lost = null;

        for (var at = 0; at < array.Count; at++)
        {
            if (array[at] is PdfReference reference && gone.Contains(reference.Id.Number))
            {
                (lost ??= []).Add(at);
            }
        }

        return lost;
    }

    private int? PageOf(PdfDictionary annotation) =>
        annotation.GetRaw(P) is PdfReference page && _removed.TryGetValue(page.Id.Number, out var index) ? index : null;

    // ---- Article threads ----

    /// <summary>
    /// Takes the beads of the pages removed out of each article, and an article all of whose beads went out of
    /// <c>/Threads</c>. Each bead is walked once, whatever the number of articles whose ring reaches it (#1008): an article
    /// that begins at a bead another article's walk took, which no valid file writes, follows that walk — it begins at the
    /// first bead the walk kept if its own went, and goes if none was kept —, and one whose ring runs into another's keeps
    /// the beads it reached first.
    /// </summary>
    private void ArticleThreads(PdfDictionary catalog, Place catalogPlace)
    {
        var threadsRaw = catalog.GetRaw(Threads);

        if (threadsRaw.AsArray() is not { } threads)
        {
            return;
        }

        // Each article, by the object the chain of references that names it ends at, and whether it goes: listed again, or
        // through another chain, it is judged once, and goes wherever it is listed.
        var ends = new ChainEnds();
        var articles = new Dictionary<PdfObjectId, bool>();

        // The articles that go, by number: each goes wherever /Threads lists it, and is reported once.
        var gone = new HashSet<int>(SeededComparer.Instance);
        var seen = new HashSet<int>(SeededComparer.Instance);

        // Each bead a walk dropped, with the first bead that walk kept: null where it kept none.
        var dropped = new Dictionary<int, PdfObjectId?>(SeededComparer.Instance);

        for (var at = 0; at < threads.Count; at++)
        {
            if (threads[at] is not PdfReference threadReference)
            {
                continue;
            }

            var article = ends.Of(threadReference);

            if (articles.TryGetValue(article, out var goes))
            {
                if (goes)
                {
                    gone.Add(threadReference.Id.Number);
                }

                continue;
            }

            articles.Add(article, false);

            if (threadReference.Resolve() is not PdfDictionary thread || thread.GetRaw(F) is not PdfReference first)
            {
                continue;
            }

            if (seen.Contains(first.Id.Number))
            {
                if (!dropped.TryGetValue(first.Id.Number, out var moved))
                {
                    continue;
                }

                if (moved is { } to)
                {
                    Edit(new Place(article, []), dictionary => dictionary.Set(F, _document.ReferenceTo(to)));
                    Report(PdfOperationCode.ThreadShortened, "An article began at a bead on a page removed that another article's ring holds.", article);
                }
                else
                {
                    gone.Add(threadReference.Id.Number);
                    articles[article] = true;
                    Report(PdfOperationCode.ThreadShortened, "Every bead of an article lay on pages removed: the article goes.", article);
                }

                continue;
            }

            // The beads, in the order /N links them from the first, each once in the whole walk: a ring that loops elsewhere
            // ends, and so does one that runs into a ring another article holds.
            var kept = new List<PdfObjectId>();
            var lost = new List<int>();

            for (PdfObjectId? id = first.Id; id is { } bead && seen.Add(bead.Number);)
            {
                if (_document.GetObject(bead) is not PdfDictionary dictionary)
                {
                    break;
                }

                if (dictionary.GetRaw(P) is PdfReference page && _removed.ContainsKey(page.Id.Number))
                {
                    lost.Add(bead.Number);
                }
                else
                {
                    kept.Add(bead);
                }

                id = dictionary.GetRaw(PdfName.N) is PdfReference next ? next.Id : null;
            }

            if (lost.Count == 0)
            {
                continue;
            }

            foreach (var bead in lost)
            {
                dropped.Add(bead, kept.Count > 0 ? kept[0] : null);
            }

            if (kept.Count == 0)
            {
                gone.Add(threadReference.Id.Number);
                articles[article] = true;
                Report(PdfOperationCode.ThreadShortened, "Every bead of an article lay on pages removed: the article goes.", article);
                continue;
            }

            for (var index = 0; index < kept.Count; index++)
            {
                var next = kept[(index + 1) % kept.Count];
                var previous = kept[(index - 1 + kept.Count) % kept.Count];
                var bead = (PdfDictionary)_document.GetObject(kept[index]);

                if ((bead.GetRaw(PdfName.N) as PdfReference)?.Id != next || (bead.GetRaw(Previous) as PdfReference)?.Id != previous ||
                    (index == 0 && !bead.ContainsKey(T)))
                {
                    Edit(new Place(kept[index], []), dictionary =>
                    {
                        dictionary.Set(PdfName.N, _document.ReferenceTo(next));
                        dictionary.Set(Previous, _document.ReferenceTo(previous));

                        if (index == 0)
                        {
                            // The first bead names its thread (ISO 32000-1, table 161).
                            dictionary.Set(T, _document.ReferenceTo(article));
                        }
                    });
                }
            }

            if (kept[0] != first.Id)
            {
                Edit(new Place(article, []), dictionary => dictionary.Set(F, _document.ReferenceTo(kept[0])));
            }

            Report(PdfOperationCode.ThreadShortened, string.Create(
                CultureInfo.InvariantCulture,
                $"{lost.Count} bead(s) of an article lay on pages removed."), article);
        }

        if (gone.Count > 0)
        {
            EditArray(catalogPlace.Below(Threads, threadsRaw), Threads, array => RemoveGone(array, gone));
        }
    }

    // ---- Destinations ----

    /// <summary>
    /// Gives the index, before the removal, of the page removed that destination <paramref name="destination"/> names: an
    /// explicit destination, a dictionary whose <c>/D</c> is one, or the name of a destination removed, looked up in the names
    /// known when asked.
    /// </summary>
    private int? Target(PdfObject? destination) => Page(Held(destination, keep: false));

    /// <summary>Gives the page removed that what a destination holds names, a name looked up in the names known when asked.</summary>
    private int? Page(Destination held) => held.Kind switch
    {
        DestinationKind.Explicit or DestinationKind.Dictionary => held.Page,
        DestinationKind.Named => _lostNames.TryGetValue(held.Name, out var index) ? index : null,
        _ => null,
    };

    /// <summary>
    /// What <paramref name="destination"/> holds: one that is an object of its own read and judged once
    /// (<see cref="_destinations"/>); one written in its owner judged each time, its name given an id where
    /// <paramref name="keep"/> says what holds it is kept.
    /// </summary>
    private Destination Held(PdfObject? destination, bool keep)
    {
        if (destination is not PdfReference reference)
        {
            return Hold(destination, keep);
        }

        var end = _targetEnds.Of(reference);

        if (!_destinations.TryGetValue(end, out var held))
        {
            held = Hold(reference.Resolve(), keep: true);
            _destinations.Add(end, held);
        }

        return held;
    }

    private Destination Hold(PdfObject? value, bool keep) => value switch
    {
        PdfArray array => new(DestinationKind.Explicit, ExplicitPage(array)),
        PdfDictionary dictionary => new(DestinationKind.Dictionary, InnerPage(dictionary.GetRaw(D))),
        PdfName name => new(DestinationKind.Named, Name: NameOf("/" + name.Value, keep)),
        PdfString text => new(DestinationKind.Named, Name: NameOf(Key(text), keep)),
        _ => default,
    };

    private int? ExplicitPage(PdfArray array) =>
        array.Count > 0 && array[0] is PdfReference page && _removed.TryGetValue(page.Id.Number, out var index) ? index : null;

    /// <summary>
    /// Gives the page removed that the <c>/D</c> of a destination dictionary names where it is an explicit destination, one
    /// that is an object of its own read once; any other <c>/D</c>, a dictionary's included, names none and is not followed.
    /// </summary>
    private int? InnerPage(PdfObject? inner)
    {
        if (inner is PdfArray array)
        {
            return ExplicitPage(array);
        }

        if (inner is not PdfReference reference)
        {
            return null;
        }

        var end = _targetEnds.Of(reference);

        if (_destinations.TryGetValue(end, out var held))
        {
            return held.Kind == DestinationKind.Explicit ? held.Page : null;
        }

        if (_noExplicit.Contains(end))
        {
            return null;
        }

        if (reference.Resolve() is not PdfArray resolved)
        {
            _noExplicit.Add(end);
            return null;
        }

        held = new(DestinationKind.Explicit, ExplicitPage(resolved));
        _destinations.Add(end, held);
        return held.Page;
    }

    /// <summary>
    /// Gives the id of the name <paramref name="key"/>: a new one where <paramref name="keep"/> says what holds it is kept;
    /// otherwise the one it has, or none — a name no destination removed gives yet.
    /// </summary>
    private int NameOf(string key, bool keep) => keep ? NameId(key) : _names.GetValueOrDefault(key, -1);

    /// <summary>Gives the id of the name <paramref name="key"/>, a new one the first time.</summary>
    private int NameId(string key)
    {
        if (!_names.TryGetValue(key, out var id))
        {
            id = _names.Count;
            _names.Add(key, id);
        }

        return id;
    }

    /// <summary>
    /// Gives the page removed that a go-to action names, or null: an action that is an object of its own read and judged once
    /// (<see cref="_actions"/>).
    /// </summary>
    private int? ActionTarget(PdfObject? action)
    {
        if (action is not PdfReference reference)
        {
            return Page(GoToDestination(action, keep: false));
        }

        var end = _targetEnds.Of(reference);

        if (!_actions.TryGetValue(end, out var held))
        {
            held = GoToDestination(reference.Resolve(), keep: true);
            _actions.Add(end, held);
        }

        return Page(held);
    }

    /// <summary>What the destination of the go-to action <paramref name="action"/> holds, nothing for another action.</summary>
    private Destination GoToDestination(PdfObject? action, bool keep) =>
        action.AsDictionary() is { } dictionary && NameIn(dictionary, S) == GoTo ? Held(dictionary.GetRaw(D), keep) : default;

    /// <summary>
    /// Gives the name <paramref name="owner"/> holds under <paramref name="key"/>, as <see cref="PdfObjectExtensions.GetName"/>
    /// does: one that is an object of its own read once (<see cref="_heldNames"/>), so that owners sharing it cost what the
    /// file holds whatever its length.
    /// </summary>
    private PdfName? NameIn(PdfDictionary owner, PdfName key)
    {
        if (owner.GetRaw(key) is not PdfReference reference)
        {
            return owner.GetRaw(key) as PdfName;
        }

        var end = _targetEnds.Of(reference);

        if (!_heldNames.TryGetValue(end, out var name))
        {
            name = reference.Resolve() as PdfName;
            _heldNames.Add(end, name);
        }

        return name;
    }

    private static string Key(PdfString text) => Convert.ToHexString(text.Bytes.Span);

    /// <summary>
    /// Gives the index before the removal of the page now at <paramref name="index"/>, <paramref name="skipped"/> holding the
    /// pages removed before the index an earlier call was given: the indexes given only grow, so that each page removed is
    /// counted once, however many links are reported.
    /// </summary>
    private int Before(int index, ref int skipped)
    {
        while (skipped < _order.Length && _order[skipped] <= index + skipped)
        {
            skipped++;
        }

        return index + skipped;
    }

    // ---- Writing ----

    private PdfDictionary? Read(Place place)
    {
        var current = _document.GetObject(place.Holder) switch
        {
            PdfDictionary dictionary => dictionary,
            PdfStream stream => stream.Dictionary,
            _ => null,
        };

        foreach (var key in place.Path)
        {
            current = current?.GetRaw(key) as PdfDictionary;
        }

        return current;
    }

    /// <summary>Changes the dictionary at <paramref name="place"/> in a writable copy of its holder, recorded in the change set.</summary>
    private void Edit(Place place, Action<PdfDictionary> change)
    {
        if (_document.GetObject(place.Holder) is not PdfDictionary holder)
        {
            return;
        }

        var writable = holder.IsReadOnly ? holder.Clone() : holder;
        var current = writable;

        foreach (var key in place.Path)
        {
            if (current.GetRaw(key) is not PdfDictionary inner)
            {
                return;
            }

            current = inner;
        }

        change(current);
        _document.SetObject(place.Holder, writable);
    }

    /// <summary>
    /// Changes the array that <paramref name="place"/> names, an object of its own, in a writable copy recorded in the
    /// change set.
    /// </summary>
    /// <returns>False where the place names no such array, and nothing is changed.</returns>
    private bool EditArray(Place place, Action<PdfArray> change)
    {
        if (place.Path.Length > 0 || _document.GetObject(place.Holder) is not PdfArray own)
        {
            return false;
        }

        var copy = own.IsReadOnly ? own.Clone() : own;
        change(copy);
        _document.SetObject(place.Holder, copy);
        return true;
    }

    /// <summary>
    /// Changes the array under <paramref name="key"/> of the dictionary at <paramref name="place"/>, or the array that place
    /// names, in a writable copy recorded in the change set.
    /// </summary>
    private void EditArray(Place place, PdfName key, Action<PdfArray> change)
    {
        if (EditArray(place, change) || place.Path.Length == 0)
        {
            return;
        }

        Edit(new Place(place.Holder, place.Path[..^1]), dictionary =>
        {
            if (dictionary.GetRaw(key) is PdfArray array)
            {
                change(array);
            }
        });
    }

    /// <summary>
    /// Removes the items at <paramref name="indexes"/>, in increasing order, in one pass: removing them one by one would move
    /// the rest of the array each time, in time that follows its length times theirs.
    /// </summary>
    private static void RemoveAll(PdfArray array, List<int> indexes)
    {
        var next = 0;
        var kept = 0;

        for (var at = 0; at < array.Count; at++)
        {
            if (next < indexes.Count && indexes[next] == at)
            {
                next++;
                continue;
            }

            array.Set(kept++, array[at]);
        }

        Truncate(array, kept);
    }

    /// <summary>Removes, in one pass, every reference to an object whose number <paramref name="gone"/> holds.</summary>
    private static void RemoveGone(PdfArray array, HashSet<int> gone)
    {
        var kept = 0;

        for (var at = 0; at < array.Count; at++)
        {
            if (array[at] is not PdfReference reference || !gone.Contains(reference.Id.Number))
            {
                array.Set(kept++, array[at]);
            }
        }

        Truncate(array, kept);
    }

    /// <summary>Keeps the first <paramref name="count"/> items, removing the others from the end, which moves none.</summary>
    private static void Truncate(PdfArray array, int count)
    {
        for (var at = array.Count - 1; at >= count; at--)
        {
            array.RemoveAt(at);
        }
    }

    private enum DestinationKind
    {
        None,
        Explicit,
        Dictionary,
        Named,
    }

    /// <summary>
    /// What a destination holds: an explicit destination, or a dictionary whose <c>/D</c> is one, and the page removed it
    /// names; or the id of a name (<see cref="NameOf"/>).
    /// </summary>
    private readonly record struct Destination(DestinationKind Kind, int? Page = null, int Name = -1);

    private void Report(PdfOperationCode code, string message, int? page, PdfObject? owner) =>
        _document.Report(new PdfOperationEntry(code, message, PdfPageIndex.From(page), (owner as PdfReference)?.Id));

    private void Report(PdfOperationCode code, string message, PdfObjectId? owner = null, int? page = null) =>
        _document.Report(new PdfOperationEntry(code, message, PdfPageIndex.From(page), owner));
}
