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
/// Each structure is walked once, every object of it entered at most once — a visited set by object number, so that a
/// loop or a structure listing an object twice ends —, and nothing is copied until a reference to drop is found: an object
/// read from the file is read-only (ADR 59), and the one an owner is written in is recorded writable in the change set,
/// with the reference left out.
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
    private static readonly PdfName Pg = PdfName.Get("Pg");
    private static readonly PdfName Previous = PdfName.Get("V");
    private static readonly PdfName S = PdfName.Get("S");
    private static readonly PdfName T = PdfName.Get("T");
    private static readonly PdfName Threads = PdfName.Get("Threads");
    private static readonly PdfName Widget = PdfName.Get("Widget");

    /// <summary>What <see cref="Content"/> gives for a reference to a link removed, which lies on no page removed.</summary>
    private const int LinkRemoved = -1;

    private readonly PdfDocument _document;
    private readonly PageList _list;
    private readonly Dictionary<int, int> _removed;
    private readonly int[] _order;
    private readonly Dictionary<string, int> _lostNames = new(StringComparer.Ordinal);
    private readonly HashSet<int> _lostAnnotations = new(SeededComparer.Instance);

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

    private void NameTree(Place rootPlace)
    {
        var visited = new HashSet<int>(SeededComparer.Instance);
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

            if (node.GetRaw(PdfName.Kids).AsArray() is { } kids)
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

            if (node.GetRaw(PdfName.Names).AsArray() is not { } pairs)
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
                var namesRaw = node.GetRaw(PdfName.Names);
                EditArray(place.Below(PdfName.Names, namesRaw), PdfName.Names, array =>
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
        var ends = new ChainEnds();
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
                if (IsLostLink(annots[at], ends, judged))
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
        value.AsDictionary() is { } annotation && annotation.GetName(PdfName.Subtype) == Link &&
        (Target(annotation.GetRaw(Dest)) ?? ActionTarget(annotation.GetRaw(A))) is not null;

    // ---- Logical structure ----

    private void Structure(PdfDictionary catalog)
    {
        if (catalog.GetRaw(PdfName.StructTreeRoot) is not PdfReference rootReference)
        {
            return;
        }

        var counts = new Dictionary<int, int>(SeededComparer.Instance);
        var visited = new HashSet<int>(SeededComparer.Instance);
        var pending = new Stack<(PdfObjectId Holder, PdfDictionary? Direct)>();
        pending.Push((rootReference.Id, null));

        while (pending.Count > 0)
        {
            var (holder, direct) = pending.Pop();

            if (direct is null && !visited.Add(holder.Number))
            {
                continue;
            }

            if ((direct ?? _document.GetObject(holder) as PdfDictionary) is not { } element)
            {
                continue;
            }

            var elementPage = element.GetRaw(Pg) is PdfReference pg && _removed.TryGetValue(pg.Id.Number, out var gone) ? gone : (int?)null;
            var kRaw = element.GetRaw(K);
            List<int>? lost = null;
            List<int>? pages = null;
            var dropAll = false;

            switch (kRaw?.Resolve())
            {
                case PdfArray kids:
                    for (var at = 0; at < kids.Count; at++)
                    {
                        if (Content(kids[at], elementPage, pending, holder) is { } page)
                        {
                            (lost ??= []).Add(at);
                            (pages ??= []).Add(page);
                        }
                    }

                    break;
                case not null:
                    if (Content(kRaw, elementPage, pending, holder) is { } only)
                    {
                        dropAll = true;
                        pages = [only];
                    }

                    break;
            }

            // An element written directly in another's /K has no place an edit names: its content is left, and not counted.
            if (direct is not null || (lost is null && !dropAll && elementPage is null))
            {
                continue;
            }

            if (lost is not null && kRaw is PdfReference { Id: var arrayId })
            {
                EditArray(new Place(arrayId, []), null, array => RemoveAll(array, lost));
            }

            Edit(new Place(holder, []), dictionary =>
            {
                if (dropAll)
                {
                    dictionary.Remove(K);
                }
                else if (lost is not null && dictionary.GetRaw(K) is PdfArray kids)
                {
                    RemoveAll(kids, lost);
                }

                if (elementPage is not null)
                {
                    dictionary.Remove(Pg);
                }
            });

            foreach (var page in pages ?? [])
            {
                counts[page] = counts.GetValueOrDefault(page) + 1;
            }
        }

        foreach (var (page, count) in counts)
        {
            var message = page >= 0
                ? string.Create(CultureInfo.InvariantCulture, $"{count} content item(s) of the logical structure lay on a page removed.")
                : string.Create(CultureInfo.InvariantCulture, $"{count} reference(s) of the logical structure named links removed.");
            Report(PdfOperationCode.StructureContentRemoved, message, page >= 0 ? page : null, (PdfObjectId?)null);
        }
    }

    /// <summary>
    /// Gives the page removed that content item <paramref name="item"/> of a structure element lies on, or null; an element
    /// below is pushed to be walked.
    /// </summary>
    private int? Content(PdfObject item, int? elementPage, Stack<(PdfObjectId, PdfDictionary?)> pending, PdfObjectId holder)
    {
        switch (item.Resolve())
        {
            case PdfInteger:
                // A marked-content identifier, on the element's page.
                return elementPage;
            case PdfDictionary dictionary when dictionary.GetName(PdfName.Type) == MarkedContentReference ||
                                                dictionary.GetName(PdfName.Type) == ObjectReference:
                if (dictionary.GetName(PdfName.Type) == ObjectReference && dictionary.GetRaw(Obj) is PdfReference target &&
                    _lostAnnotations.Contains(target.Id.Number))
                {
                    // A link a page that stays held, removed for pointing at a page removed.
                    return LinkRemoved;
                }

                return dictionary.GetRaw(Pg) is PdfReference pg
                    ? _removed.TryGetValue(pg.Id.Number, out var page) ? page : null
                    : elementPage;
            case PdfDictionary dictionary:
                pending.Push(item is PdfReference reference ? (reference.Id, null) : (holder, dictionary));
                return null;
            default:
                return null;
        }
    }

    // ---- Fields and widgets ----

    private void FormFields(PdfDictionary catalog, Place catalogPlace)
    {
        var gone = new HashSet<int>(SeededComparer.Instance);

        // An array the pages removed share is read once, and an annotation they name once, however many name it (#936).
        var ends = new ChainEnds();
        var arrays = new HashSet<PdfObjectId>();
        var seen = new HashSet<PdfObjectId>();

        foreach (var (number, _) in _removed)
        {
            if (_document.GetObject(number) is not PdfDictionary page || page.GetRaw(PdfName.Annots) is not { } annotsRaw ||
                (annotsRaw is PdfReference array && !arrays.Add(ends.Of(array))) || annotsRaw.AsArray() is not { } annots)
            {
                continue;
            }

            for (var at = 0; at < annots.Count; at++)
            {
                if (annots[at] is PdfReference reference && seen.Add(reference.Id) &&
                    reference.Resolve() is PdfDictionary annotation && annotation.GetName(PdfName.Subtype) == Widget)
                {
                    gone.Add(reference.Id.Number);
                }
            }
        }

        var formRaw = catalog.GetRaw(AcroForm);

        if (gone.Count == 0 || formRaw.AsDictionary() is not { } form || form.GetRaw(Fields) is not { } fieldsRaw ||
            fieldsRaw.AsArray() is not { } fields)
        {
            return;
        }

        // Fields in the order a walk down meets them; read backward, every field comes after the fields below it.
        var order = new List<PdfObjectId>();
        var visited = new HashSet<int>(SeededComparer.Instance);
        var pending = new Stack<PdfObjectId>();
        Push(fields, pending);

        while (pending.Count > 0)
        {
            var id = pending.Pop();

            if (!visited.Add(id.Number) || _document.GetObject(id) is not PdfDictionary field)
            {
                continue;
            }

            order.Add(id);

            if (field.GetArray(PdfName.Kids) is { } kids)
            {
                Push(kids, pending);
            }
        }

        for (var at = order.Count - 1; at >= 0; at--)
        {
            var id = order[at];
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

            if (field.GetRaw(PdfName.Kids) is not { } kidsRaw || kidsRaw.AsArray() is not { Count: > 0 } kids)
            {
                continue;
            }

            var lost = Lost(kids, gone);

            if (lost is null)
            {
                continue;
            }

            if (lost.Count == kids.Count)
            {
                gone.Add(id.Number);
                Report(PdfOperationCode.FieldRemoved, "Every widget of a field lay on pages removed.", null, id);
            }
            else
            {
                EditArray(new Place(id, []).Below(PdfName.Kids, kidsRaw), PdfName.Kids, array => RemoveAll(array, lost));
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

    private static void Push(PdfArray kids, Stack<PdfObjectId> pending)
    {
        for (var at = kids.Count - 1; at >= 0; at--)
        {
            if (kids[at] is PdfReference reference)
            {
                pending.Push(reference.Id);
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

            // The beads, in the order /N links them from the first, each once: a ring that loops elsewhere ends.
            var beads = new List<PdfObjectId>();
            var kept = new List<PdfObjectId>();
            var seen = new HashSet<int>(SeededComparer.Instance);

            for (PdfObjectId? id = first.Id; id is { } bead && seen.Add(bead.Number);)
            {
                if (_document.GetObject(bead) is not PdfDictionary dictionary)
                {
                    break;
                }

                beads.Add(bead);

                if (!(dictionary.GetRaw(P) is PdfReference page && _removed.ContainsKey(page.Id.Number)))
                {
                    kept.Add(bead);
                }

                id = dictionary.GetRaw(PdfName.N) is PdfReference next ? next.Id : null;
            }

            if (kept.Count == beads.Count)
            {
                continue;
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
                $"{beads.Count - kept.Count} bead(s) of an article lay on pages removed."), null, threadReference.Id);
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
