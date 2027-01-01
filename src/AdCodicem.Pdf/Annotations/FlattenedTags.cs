using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// Has the drawings of annotations whose words are in what they show stay in the logical structure of a tagged document, where the annotations were: the
/// element that held the annotation holds marked content of its page instead, and is a <c>Span</c> where it was an <c>Annot</c>, or a <c>Note</c> of nothing else.
/// </summary>
/// <remarks>
/// It goes through the parent tree once to find the elements, and once to add them to the entries of the pages, whose length gives the number of what is
/// marked next. A drawing whose annotation no element holds, as the element itself says, is an artifact, as is one on a page whose entry is no list.
/// </remarks>
internal sealed class FlattenedTags
{
    private const int EntryCost = 16;

    private static readonly PdfName ActualText = PdfName.Get("ActualText");
    private static readonly PdfName Alt = PdfName.Get("Alt");
    private static readonly PdfName K = PdfName.Get("K");
    private static readonly PdfName Mcid = PdfName.Get("MCID");
    private static readonly PdfName Mcr = PdfName.Get("MCR");
    private static readonly PdfName NoteType = PdfName.Get("Note");
    private static readonly PdfName Obj = PdfName.Get("Obj");
    private static readonly PdfName Objr = PdfName.Get("OBJR");
    private static readonly PdfName ParentTree = PdfName.Get("ParentTree");
    private static readonly PdfName ParentTreeNextKey = PdfName.Get("ParentTreeNextKey");
    private static readonly PdfName Pg = PdfName.Get("Pg");
    private static readonly PdfName S = PdfName.Get("S");
    private static readonly PdfName Span = PdfName.Get("Span");
    private static readonly PdfName StructParent = PdfName.Get("StructParent");
    private static readonly PdfName StructParents = PdfName.Get("StructParents");

    private readonly PdfDocument _document;
    private readonly HashSet<PdfObjectId> _gone;
    private readonly DefaultDescription _descriptions;
    private readonly Action<long> _weigh;
    private readonly Dictionary<PdfObjectId, Drawing> _drawings = [];

    /// <summary>The lists of kids that are objects of their own, given to an element already.</summary>
    private readonly HashSet<PdfObjectId> _lists = [];

    /// <summary>What the parent tree holds under the keys of the annotations and of their pages.</summary>
    private readonly Dictionary<long, PdfObject> _entries = new(SeededComparer.Instance);

    /// <summary>The elements added to the entry of each page, by its key.</summary>
    private readonly Dictionary<long, PageEntry> _pages = new(SeededComparer.Instance);

    /// <summary>The keys given to the pages that had none, or no entry for it.</summary>
    private readonly Dictionary<PdfObjectId, long> _keys = [];

    /// <summary>How many drawings of each page are described.</summary>
    private readonly Dictionary<PdfObjectId, int> _said = [];

    /// <summary>The largest key of the tree.</summary>
    private long _largest = -1;

    /// <summary>Prepares the tags of a document's drawings.</summary>
    /// <param name="document">The document.</param>
    /// <param name="gone">The annotations the edit takes out of the document, and of its structure.</param>
    /// <param name="descriptions">Tells the text someone wrote from the library's.</param>
    /// <param name="weigh">Weighs what is gone through again.</param>
    public FlattenedTags(PdfDocument document, HashSet<PdfObjectId> gone, DefaultDescription descriptions, Action<long> weigh) =>
        (_document, _gone, _descriptions, _weigh) = (document, gone, descriptions, weigh);

    /// <summary>An annotation drawn whose words are in its drawing.</summary>
    /// <param name="Page">Its page.</param>
    /// <param name="Key">Its key in the parent tree.</param>
    /// <param name="Words">What someone said the picture it is shows; null where nobody did, or it shows words.</param>
    private sealed record Drawing(PdfObjectId Page, long Key, string? Words)
    {
        /// <summary>Gets or sets the number of the marked content it becomes; null for an artifact.</summary>
        public int? Mark { get; set; }
    }

    /// <summary>What a page's entry of the parent tree gains.</summary>
    /// <param name="First">The number of the first content marked.</param>
    private sealed record PageEntry(int First)
    {
        /// <summary>Gets the elements of what is marked, in the order of the numbers.</summary>
        public List<PdfObject> Added { get; } = [];
    }

    /// <summary>Gets the numbers of the elements that hold marked content in place of an annotation.</summary>
    public HashSet<int> Elements { get; } = new(SeededComparer.Instance);

    /// <summary>Notes that <paramref name="annotation"/> is drawn into <paramref name="page"/>, where its drawing shows what it says.</summary>
    /// <param name="page">The page.</param>
    /// <param name="annotation">What it is.</param>
    /// <param name="entry">What the page lists.</param>
    /// <param name="dictionary">The dictionary of the annotation.</param>
    public void Note(PdfObjectId page, PdfAnnotation annotation, PdfObject entry, PdfDictionary dictionary)
    {
        if (annotation is PdfFreeTextAnnotation or PdfStampAnnotation && entry is PdfReference reference && dictionary.GetRaw(StructParent).AsInteger() is { } key && _gone.Contains(reference.Target()))
        {
            _ = _drawings.TryAdd(reference.Target(), new Drawing(page, key, _descriptions.OfPicture(annotation, dictionary)));
        }
    }

    /// <summary>Gives the number of the marked content the drawing of <paramref name="entry"/> is; null for an artifact, as on every page but the first that lists it.</summary>
    public int? MarkOf(PdfObjectId page, PdfObject entry) =>
        entry is PdfReference reference && _drawings.TryGetValue(reference.Target(), out var drawing) && drawing.Page == page ? drawing.Mark : null;

    /// <summary>Gives how many of the drawings of <paramref name="page"/> the structure now describes with what was said of them, which is then not lost.</summary>
    public int SaidOn(PdfObjectId page) => _said.GetValueOrDefault(page);

    /// <summary>Gives the pages that had no key in the parent tree the one their drawings are under, once the annotations are taken out of them.</summary>
    public void WriteKeys()
    {
        foreach (var (page, key) in _keys)
        {
            var changed = ((PdfDictionary)_document.GetObject(page)).Clone();
            changed.Set(StructParents, PdfInteger.Create(key));
            _document.SetObject(page, changed);
        }
    }

    /// <summary>Has the elements of what was noted hold marked content of the pages, before the annotations are taken out.</summary>
    public void Write()
    {
        if (_drawings.Count == 0 || _document.Trailer.GetRaw(PdfName.Root) is not PdfReference catalog
            || _document.Catalog.GetRaw(PdfName.StructTreeRoot) is not { } raw || raw.AsDictionary() is not { } root)
        {
            return;
        }

        var place = new ObjectPlace(catalog.Target(), []).EndBelow(PdfName.StructTreeRoot, raw);
        var pruning = new StructurePruning(_document, new(SeededComparer.Instance), new(SeededComparer.Instance), new(SeededComparer.Instance), _weigh);
        var wanted = new HashSet<long>(SeededComparer.Instance);

        // What the file says is next is often behind what its tree has.
        _largest = (root.GetInteger(ParentTreeNextKey) ?? 0) - 1;

        foreach (var drawing in _drawings.Values)
        {
            _ = wanted.Add(drawing.Key);

            if (KeyOf(drawing.Page) is { } key)
            {
                _ = wanted.Add(key);
            }
        }

        EditTree((key, value) =>
        {
            _largest = Math.Max(_largest, key);

            if (wanted.Contains(key))
            {
                _ = _entries.TryAdd(key, value);
            }

            return value;
        });

        var elements = new Dictionary<PdfObjectId, Dictionary<PdfObjectId, Drawing>>();

        foreach (var (annotation, drawing) in _drawings)
        {
            if (_entries.GetValueOrDefault(drawing.Key) is not PdfReference element)
            {
                continue;
            }

            if (!elements.TryGetValue(element.Target(), out var held))
            {
                elements.Add(element.Target(), held = []);
            }

            held.Add(annotation, drawing);
        }

        foreach (var (element, held) in elements)
        {
            Retag(element, held);
        }

        if (_pages.Count == 0)
        {
            return;
        }

        var known = new HashSet<long>(SeededComparer.Instance);

        EditTree((key, value) =>
        {
            if (!_pages.TryGetValue(key, out var page) || !known.Add(key))
            {
                return value;
            }

            _weigh(page.First * (long)EntryCost);
            var parents = value.AsArray()!.Clone();
            page.Added.ForEach(parents.Add);

            if (value is not PdfReference reference)
            {
                return parents;
            }

            _document.SetObject(reference.Target(), parents);
            return value;
        });

        if (_keys.Count > 0)
        {
            place.Edit(_document, AddEntries, keepsCopy: true);
        }

        void EditTree(Func<long, PdfObject, PdfObject> change) => pruning.EditTree(
            place.EndBelow(ParentTree, root.GetRaw(ParentTree)), root.GetRaw(ParentTree), NumberTree.Nums, (key, value) => key.AsInteger() is { } number ? change(number, value) : value);
    }

    /// <summary>Has an element hold the marked content the annotations it held become, and gives each its number.</summary>
    private void Retag(PdfObjectId id, Dictionary<PdfObjectId, Drawing> drawings)
    {
        if (_document.GetObject(id) is not PdfDictionary element || element.GetRaw(K) is not { } held
            || (held is PdfReference shared && held.AsArray() is not null && !_lists.Add(shared.Target())))
        {
            // Of the elements that share a list of kids, however long, the first alone is given one of its own.
            return;
        }

        var kids = held.AsArray() ?? new PdfArray([held]);
        PdfArray? written = null;
        Drawing? last = null;

        for (var at = 0; at < kids.Count; at++)
        {
            if (kids[at].AsDictionary() is not { } kid || kid.GetName(PdfName.Type) != Objr || kid.GetRaw(Obj) is not PdfReference named
                || !drawings.TryGetValue(named.Target(), out var drawing) || drawing.Mark is not null || EntryOf(drawing.Page) is not { } page)
            {
                continue;
            }

            drawing.Mark = page.First + page.Added.Count;
            page.Added.Add(_document.ReferenceTo(id));
            last = drawing;
            var content = new PdfDictionary(3);
            content.Set(PdfName.Type, Mcr);
            content.Set(Pg, _document.ReferenceTo(drawing.Page));
            content.Set(Mcid, PdfInteger.Create(drawing.Mark.Value));
            (written ??= kids.Clone()).Set(at, content);
        }

        if (written is null)
        {
            return;
        }

        var changed = element.Clone();
        changed.Set(K, written);

        // One that still holds an annotation stays the element of that, and a note that says something else a note.
        if ((changed.GetName(S) == AnnotationKeys.Annot || (changed.GetName(S) == NoteType && kids.All(static kid => kid.AsDictionary().GetName(PdfName.Type) == Objr)))
            && !written.Any(kid => kid.AsDictionary().GetName(PdfName.Type) == Objr && !IsGone(kid)))
        {
            changed.Set(S, Span);
        }

        // Of an element that holds something else too, it would be said in place of that.
        if (last is { Words: { } words } && !changed.ContainsKey(Alt) && !changed.ContainsKey(ActualText) && written.Count(kid => !IsGone(kid)) == 1)
        {
            changed.Set(Alt, PdfString.FromText(words));
            _said[last.Page] = _said.GetValueOrDefault(last.Page) + 1;
        }

        _ = Elements.Add(id.Number);
        _document.SetObject(id, changed);
    }

    /// <summary>Tells whether a kid of an element is an annotation taken out of the document.</summary>
    private bool IsGone(PdfObject kid) => kid.AsDictionary() is { } held && held.GetName(PdfName.Type) == Objr && held.GetRaw(Obj) is PdfReference named && _gone.Contains(named.Target());

    /// <summary>Gives what the entry of a page gains, under a key of its own where the page has none; null where its entry is no list.</summary>
    private PageEntry? EntryOf(PdfObjectId page)
    {
        if ((_keys.TryGetValue(page, out var given) ? given : KeyOf(page)) is { } key)
        {
            if (_pages.TryGetValue(key, out var known))
            {
                return known;
            }

            if (_entries.TryGetValue(key, out var value))
            {
                return value.AsArray() is { } parents ? _pages[key] = new PageEntry(parents.Count) : null;
            }
        }

        // No valid file has a key past what an integer of a file may be.
        if (_largest >= int.MaxValue - 1)
        {
            return null;
        }

        _keys.Add(page, ++_largest);
        return _pages[_largest] = new PageEntry(0);
    }

    private long? KeyOf(PdfObjectId page) => _document.GetObject(page).AsDictionary()?.GetRaw(StructParents).AsInteger();

    /// <summary>Gives each page a key was given to its entry, in a tree of their own below the root of the parent tree: their keys are past all it has.</summary>
    private void AddEntries(PdfDictionary root)
    {
        List<NumberTree.Entry> entries = [.. _keys.Values.Order().Select(key => new NumberTree.Entry(key, new PdfArray(_pages[key].Added)))];
        var added = NumberTree.Build(entries, new Sink(_document));

        if (root.GetRaw(ParentTree).AsDictionary() is { } tree)
        {
            added.Set(NumberTree.Limits, new PdfArray([PdfInteger.Create(entries[0].Key), PdfInteger.Create(entries[^1].Key)]));
            var below = tree.Clone();
            var kids = tree.GetArray(PdfName.Kids)?.Clone() ?? new PdfArray(2);

            // A root that is a leaf becomes one of its kids.
            if (tree.GetArray(NumberTree.Nums) is { Count: >= 2 } pairs)
            {
                var leaf = new PdfDictionary(2);
                leaf.Set(NumberTree.Limits, new PdfArray([pairs[0], pairs[(pairs.Count / 2 * 2) - 2]]));
                leaf.Set(NumberTree.Nums, tree.GetRaw(NumberTree.Nums)!);
                kids.Add(_document.AddObject(leaf));
            }

            // A root has none; one that wrongly has would hide the keys added.
            _ = below.Remove(NumberTree.Limits);
            _ = below.Remove(NumberTree.Nums);
            kids.Add(_document.AddObject(added));
            below.Set(PdfName.Kids, kids);
            added = below;
        }

        if (root.GetRaw(ParentTree) is PdfReference reference)
        {
            _document.SetObject(reference.Target(), added);
        }
        else
        {
            root.Set(ParentTree, added);
        }

        if (root.ContainsKey(ParentTreeNextKey))
        {
            root.Set(ParentTreeNextKey, PdfInteger.Create(_largest + 1));
        }
    }

    /// <summary>Places the nodes of the tree added.</summary>
    private sealed class Sink(PdfDocument document) : NumberTree.ISink
    {
        public PdfReference Add(PdfObject value) => document.AddObject(value);
    }
}
