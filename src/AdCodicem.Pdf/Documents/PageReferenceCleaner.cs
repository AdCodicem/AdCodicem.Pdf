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
/// Each structure is walked once, every object of it entered at most once: a node, an element, a field or a bead by its
/// number, so that a loop or a structure listing an object twice ends, and an array that owners share, of annotations,
/// kids or names, by the object its chain of references ends at, so that owners sharing one cost what the file holds
/// rather than owners times items (#936, #1007, #1008). The logical structure is walked from its root, then from the
/// elements its parent tree names that the root does not reach (#1009). Nothing is copied until a reference to drop is
/// found: an object read from the file is read-only (ADR 59), and the one an owner is written in is recorded writable in
/// the change set, with the reference left out.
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
    private static readonly PdfName T = PdfName.Get("T");
    private static readonly PdfName Threads = PdfName.Get("Threads");
    private static readonly PdfName Widget = PdfName.Get("Widget");

    /// <summary>What <see cref="StructureWalk"/> gives for a reference to a link removed, which lies on no page removed.</summary>
    private const int LinkRemoved = -1;

    private readonly PdfDocument _document;
    private readonly PageList _list;
    private readonly Dictionary<int, int> _removed;
    private readonly int[] _order;
    private readonly Dictionary<string, int> _lostNames = new(StringComparer.Ordinal);
    private readonly HashSet<int> _lostAnnotations = new(SeededComparer.Instance);

    /// <summary>The ends of the chains of references the walks meet, each found once.</summary>
    private readonly ChainEnds _ends = new();

    /// <summary>Each annotation a page removed lists, with the index before the removal of the first such page.</summary>
    private readonly Dictionary<PdfObjectId, int> _annotationPages = [];

    /// <summary>The widgets among <see cref="_annotationPages"/>, by number, as a field's <c>/Kids</c> names them.</summary>
    private readonly HashSet<int> _widgets = new(SeededComparer.Instance);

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
        Links();
        RemovedAnnotations();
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
                    _lostNames["/" + key.Value] = page;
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
        var arrays = new HashSet<PdfObjectId>();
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

            if ((kidsRaw is not PdfReference sharedKids || arrays.Add(_ends.Of(sharedKids))) && kidsRaw.AsArray() is { } kids)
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
                var end = _ends.Of(sharedNames);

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
                if (pairs[at].Resolve() is PdfString key && Target(pairs[at + 1]) is { } page)
                {
                    (lost ??= []).Add(at);
                    _lostNames[Key(key)] = page;
                    Report(PdfOperationCode.NamedDestinationRemoved, $"Named destination ({key.ToText()}) pointed at a page removed.", page, pairs[at + 1]);
                }
            }

            if (lost is not null)
            {
                EditArray(namesPlace, PdfName.Names, array =>
                {
                    for (var at = lost.Count - 1; at >= 0; at--)
                    {
                        array.RemoveAt(lost[at] + 1);
                        array.RemoveAt(lost[at]);
                    }
                });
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
                Report(PdfOperationCode.OutlineDestinationRemoved, "An outline item pointed at a page removed: it stays, without a destination.", index, id);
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
        var arrays = new HashSet<PdfObjectId>();
        var judged = new Dictionary<PdfObjectId, bool>();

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
                var end = _ends.Of(arrayReference);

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
                if (IsLostLink(annots[at], judged))
                {
                    (lost ??= []).Add(at);
                    Report(PdfOperationCode.LinkRemoved, "A link pointed at a page removed.", Before(index), annots[at]);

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
    private bool IsLostLink(PdfObject item, Dictionary<PdfObjectId, bool> judged)
    {
        if (item is not PdfReference reference)
        {
            return PointsAtRemoved(item);
        }

        var end = _ends.Of(reference);

        if (!judged.TryGetValue(end, out var lost))
        {
            lost = PointsAtRemoved(item);
            judged.Add(end, lost);
        }

        return lost;
    }

    /// <summary>Determines whether <paramref name="value"/> is a link to a page removed.</summary>
    private bool PointsAtRemoved(PdfObject value) =>
        value.AsDictionary() is { } annotation && annotation.GetName(PdfName.Subtype) == Link &&
        (Target(annotation.GetRaw(Dest)) ?? ActionTarget(annotation.GetRaw(A))) is not null;

    // ---- Logical structure ----

    /// <summary>
    /// Takes out of the logical structure the content that lay on a page removed and the references to its annotations or to
    /// a link removed: the tree from its root, then the elements its parent tree names that the tree does not reach (#1009),
    /// as LiveCycle writes a widget's <c>Form</c> element, each from its topmost ancestor the tree does not reach either, so
    /// that no element a rewrite keeps still names them.
    /// </summary>
    private void Structure(PdfDictionary catalog)
    {
        if (catalog.GetRaw(PdfName.StructTreeRoot) is not PdfReference rootReference)
        {
            return;
        }

        var walk = new StructureWalk(this);
        walk.Enter(rootReference.Id);

        if (rootReference.Resolve() is PdfDictionary root)
        {
            walk.Detached(root.GetRaw(ParentTree));
        }

        walk.Report();
    }

    /// <summary>
    /// A walk of the logical structure. It enters each indirect element once, by number, and a <c>/K</c> array that is an object
    /// of its own once, under the element that names it first, by the object its chain of references ends at (#1007, #1008):
    /// an element written directly in such an array is walked once, and an array many elements share, or one an element in it
    /// names again, costs what the file holds. An element that names an array another named first, which no valid file
    /// writes, has no kids here: the array is judged once, by the page of the element that named it first.
    /// </summary>
    private sealed class StructureWalk(PageReferenceCleaner cleaner)
    {
        private readonly Dictionary<int, int> _counts = new(SeededComparer.Instance);
        private readonly HashSet<int> _visited = new(SeededComparer.Instance);
        private readonly HashSet<PdfObjectId> _arrays = [];
        private readonly Stack<(PdfObjectId Holder, PdfDictionary? Direct)> _pending = new();

        /// <summary>The values of the parent tree that are objects of their own, read once, by the object their chain ends at.</summary>
        private readonly HashSet<PdfObjectId> _values = [];
        private readonly HashSet<int> _listed = new(SeededComparer.Instance);

        /// <summary>The elements the parent tree names that the tree does not reach, once each, in the tree's order.</summary>
        private readonly List<PdfObjectId> _candidates = [];

        /// <summary>Walks the element, or root, <paramref name="id"/> and every element below it not walked yet.</summary>
        public void Enter(PdfObjectId id)
        {
            _pending.Push((id, null));
            Drain();
        }

        /// <summary>
        /// Walks the elements the parent tree at <paramref name="parentTree"/> names that no walk entered, each from its
        /// topmost ancestor through <c>/P</c> that none entered either, each element climbed through once.
        /// </summary>
        public void Detached(PdfObject? parentTree)
        {
            var entries = new ParentTreeEntries(this);
            NumberTree.Read(parentTree, ref entries);
            var climbed = new HashSet<int>(SeededComparer.Instance);

            foreach (var candidate in _candidates)
            {
                if (_visited.Contains(candidate.Number) || cleaner._document.GetObject(candidate) is not PdfDictionary element ||
                    !StructureIndex.Structural(element))
                {
                    continue;
                }

                var top = Topmost(candidate, element, climbed);

                // The ancestor may not list it: it is walked on its own then.
                _pending.Push((candidate, null));
                Enter(top);
            }
        }

        /// <summary>Lists the elements one value of the parent tree names that no walk entered.</summary>
        public void Entry(PdfObject value)
        {
            var resolved = value;

            if (value is PdfReference reference)
            {
                // An array of elements many keys share, or an element many annotations name, is read once.
                if (!_values.Add(cleaner._ends.Of(reference)))
                {
                    return;
                }

                resolved = reference.Resolve();
            }

            if (resolved is not PdfArray items)
            {
                List(value);
                return;
            }

            for (var at = 0; at < items.Count; at++)
            {
                List(items[at]);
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
                cleaner.Report(PdfOperationCode.StructureContentRemoved, message, page >= 0 ? page : null, (PdfObjectId?)null);
            }
        }

        private void List(PdfObject item)
        {
            if (item is PdfReference { Id: var id } && !_visited.Contains(id.Number) && _listed.Add(id.Number))
            {
                _candidates.Add(id);
            }
        }

        /// <summary>
        /// Gives the topmost element above <paramref name="id"/>, through <c>/P</c>, that no walk entered, or a structure root
        /// other than the document's that it reaches, which a rewrite keeps with what it leads to.
        /// </summary>
        private PdfObjectId Topmost(PdfObjectId id, PdfDictionary element, HashSet<int> climbed)
        {
            var top = id;
            _ = climbed.Add(id.Number);

            while (element.GetRaw(P) is PdfReference parent && !_visited.Contains(parent.Id.Number) && climbed.Add(parent.Id.Number) &&
                   cleaner._document.GetObject(parent.Id) is PdfDictionary above)
            {
                if (!StructureIndex.Structural(above))
                {
                    return above.GetName(PdfName.Type) == PdfName.StructTreeRoot ? parent.Id : top;
                }

                top = parent.Id;
                element = above;
            }

            return top;
        }

        private void Drain()
        {
            while (_pending.TryPop(out var item))
            {
                var (holder, direct) = item;

                if (direct is null && !_visited.Add(holder.Number))
                {
                    continue;
                }

                if ((direct ?? cleaner._document.GetObject(holder) as PdfDictionary) is not { } element)
                {
                    continue;
                }

                Clean(holder, direct, element);
            }
        }

        private void Clean(PdfObjectId holder, PdfDictionary? direct, PdfDictionary element)
        {
            var elementPage = element.GetRaw(Pg) is PdfReference pg && cleaner._removed.TryGetValue(pg.Id.Number, out var gone) ? gone : (int?)null;
            var kRaw = element.GetRaw(K);
            var kids = kRaw;
            PdfObjectId? array = null;

            if (kRaw is PdfReference kReference)
            {
                var end = cleaner._ends.Of(kReference);
                kids = _arrays.Contains(end) ? null : kReference.Resolve();

                if (kids is PdfArray)
                {
                    _ = _arrays.Add(end);
                    array = end;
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
                cleaner.EditArray(new Place(arrayId, []), null, items => RemoveAll(items, lost));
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
            switch (item.Resolve())
            {
                case PdfInteger:
                    // A marked-content identifier, on the element's page.
                    return elementPage;
                case PdfDictionary dictionary when dictionary.GetName(PdfName.Type) == MarkedContentReference ||
                                                    dictionary.GetName(PdfName.Type) == ObjectReference:
                    if (dictionary.GetName(PdfName.Type) == ObjectReference && dictionary.GetRaw(Obj) is PdfReference target)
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
                    }

                    return dictionary.GetRaw(Pg) is PdfReference pg
                        ? cleaner._removed.TryGetValue(pg.Id.Number, out var page) ? page : null
                        : elementPage;
                case PdfDictionary dictionary:
                    _pending.Push(item is PdfReference reference ? (reference.Id, null) : (holder, dictionary));
                    return null;
                default:
                    return null;
            }
        }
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
        var arrays = new HashSet<PdfObjectId>();

        foreach (var (number, index) in _removed)
        {
            if (_document.GetObject(number) is not PdfDictionary page || page.GetRaw(PdfName.Annots) is not { } annotsRaw ||
                (annotsRaw is PdfReference array && !arrays.Add(_ends.Of(array))) || annotsRaw.AsArray() is not { } annots)
            {
                continue;
            }

            for (var at = 0; at < annots.Count; at++)
            {
                if (annots[at] is PdfReference reference && _annotationPages.TryAdd(reference.Id, index) &&
                    reference.Resolve() is PdfDictionary annotation && annotation.GetName(PdfName.Subtype) == Widget)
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
        var arrays = new HashSet<PdfObjectId>();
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

            if (field.GetRaw(PdfName.Kids) is { } kidsRaw && (kidsRaw is not PdfReference shared || arrays.Add(_ends.Of(shared))) &&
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

            if (gone.Contains(id.Number))
            {
                Report(
                    field.ContainsKey(T) ? PdfOperationCode.FieldRemoved : PdfOperationCode.WidgetRemoved,
                    "A widget lay on a page removed.",
                    PageOf(field),
                    id);
                continue;
            }

            if (field.GetRaw(PdfName.Kids) is not { } kidsRaw)
            {
                continue;
            }

            // An array of its own is edited where its chain of references ends; one written in the field, in the field.
            var place = new Place(id, [PdfName.Kids]);

            if (kidsRaw is PdfReference shared)
            {
                var end = _ends.Of(shared);

                if (judged.TryGetValue(end, out var emptied))
                {
                    if (emptied)
                    {
                        gone.Add(id.Number);
                        Report(PdfOperationCode.FieldRemoved, "Every widget of a field lay on pages removed.", null, id);
                    }

                    continue;
                }

                place = new Place(end, []);
                judged.Add(end, false);
            }

            if (kidsRaw.AsArray() is not { Count: > 0 } kids || Lost(kids, gone) is not { } lost)
            {
                continue;
            }

            if (lost.Count == kids.Count)
            {
                gone.Add(id.Number);

                if (place.Path.Length == 0)
                {
                    judged[place.Holder] = true;
                }

                Report(PdfOperationCode.FieldRemoved, "Every widget of a field lay on pages removed.", null, id);
            }
            else
            {
                EditArray(place, PdfName.Kids, array => RemoveAll(array, lost));
            }
        }

        var formPlace = catalogPlace.Below(AcroForm, formRaw);

        if (Lost(fields, gone) is { } roots)
        {
            EditArray(formPlace.Below(Fields, fieldsRaw), Fields, array => RemoveAll(array, roots));
        }

        if (form.GetRaw(CalculationOrder) is { } orderRaw && orderRaw.AsArray() is { } calculation && Lost(calculation, gone) is { } calculated)
        {
            EditArray(formPlace.Below(CalculationOrder, orderRaw), CalculationOrder, array => RemoveAll(array, calculated));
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

        List<int>? emptied = null;
        var visited = new HashSet<int>(SeededComparer.Instance);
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

            if (!visited.Add(threadReference.Id.Number))
            {
                // An article listed again goes again where it went, and is reported once.
                if (gone.Contains(threadReference.Id.Number))
                {
                    (emptied ??= []).Add(at);
                }

                continue;
            }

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
                    Edit(new Place(threadReference.Id, []), dictionary => dictionary.Set(F, _document.ReferenceTo(to)));
                    Report(PdfOperationCode.ThreadShortened, "An article began at a bead on a page removed that another article's ring holds.", null, threadReference.Id);
                }
                else
                {
                    (emptied ??= []).Add(at);
                    gone.Add(threadReference.Id.Number);
                    Report(PdfOperationCode.ThreadShortened, "Every bead of an article lay on pages removed: the article goes.", null, threadReference.Id);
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
                (emptied ??= []).Add(at);
                gone.Add(threadReference.Id.Number);
                Report(PdfOperationCode.ThreadShortened, "Every bead of an article lay on pages removed: the article goes.", null, threadReference.Id);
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
                            dictionary.Set(T, _document.ReferenceTo(threadReference.Id));
                        }
                    });
                }
            }

            if (kept[0] != first.Id)
            {
                Edit(new Place(threadReference.Id, []), dictionary => dictionary.Set(F, _document.ReferenceTo(kept[0])));
            }

            Report(PdfOperationCode.ThreadShortened, string.Create(
                CultureInfo.InvariantCulture,
                $"{lost.Count} bead(s) of an article lay on pages removed."), null, threadReference.Id);
        }

        if (emptied is not null)
        {
            EditArray(catalogPlace.Below(Threads, threadsRaw), Threads, array => RemoveAll(array, emptied));
        }
    }

    // ---- Destinations ----

    /// <summary>Gives the index, before the removal, of the page removed that destination <paramref name="destination"/> names.</summary>
    private int? Target(PdfObject? destination) => destination?.Resolve() switch
    {
        PdfArray { Count: > 0 } array when array[0] is PdfReference page && _removed.TryGetValue(page.Id.Number, out var index) => index,
        PdfDictionary dictionary when dictionary.GetRaw(D) is { } inner && inner.Resolve() is PdfArray => Target(inner),
        PdfName name when _lostNames.TryGetValue("/" + name.Value, out var index) => index,
        PdfString text when _lostNames.TryGetValue(Key(text), out var index) => index,
        _ => null,
    };

    /// <summary>Gives the page removed that a go-to action names, or null.</summary>
    private int? ActionTarget(PdfObject? action) =>
        action.AsDictionary() is { } dictionary && dictionary.GetName(S) == GoTo ? Target(dictionary.GetRaw(D)) : null;

    private static string Key(PdfString text) => Convert.ToHexString(text.Bytes.Span);

    /// <summary>Gives the index before the removal of the page now at <paramref name="index"/>.</summary>
    private int Before(int index)
    {
        var before = index;

        for (var at = 0; at < _order.Length && _order[at] <= before; at++)
        {
            before++;
        }

        return before;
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
    /// Changes the array under <paramref name="key"/> of the dictionary at <paramref name="place"/>, or, with no key, the
    /// array <paramref name="place"/> names, in a writable copy recorded in the change set.
    /// </summary>
    private void EditArray(Place place, PdfName? key, Action<PdfArray> change)
    {
        if (place.Path.Length == 0 && _document.GetObject(place.Holder) is PdfArray own)
        {
            var copy = own.IsReadOnly ? own.Clone() : own;
            change(copy);
            _document.SetObject(place.Holder, copy);
            return;
        }

        if (key is null || place.Path.Length == 0)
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

    private static void RemoveAll(PdfArray array, List<int> indexes)
    {
        for (var at = indexes.Count - 1; at >= 0; at--)
        {
            if (indexes[at] < array.Count)
            {
                array.RemoveAt(indexes[at]);
            }
        }
    }

    private void Report(PdfOperationCode code, string message, int? page, PdfObject? owner) =>
        _document.Report(new PdfOperationEntry(code, message, PdfPageIndex.From(page), (owner as PdfReference)?.Id));

    private void Report(PdfOperationCode code, string message, int? page, PdfObjectId? owner) =>
        _document.Report(new PdfOperationEntry(code, message, PdfPageIndex.From(page), owner));
}
