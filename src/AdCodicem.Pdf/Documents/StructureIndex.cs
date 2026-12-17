using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What a document's structure tree holds, worked out once for every part of an assembly that gives the document (M06,
/// slice 9, #944): each element a walk of the tree enters, in that order, the parent it is met under first and where it
/// stands among that parent's kids; each piece of content an element lists, with the page it lies on; the elements that
/// list none, with their page; and the parent tree's entries. A part derives from it which elements live — from the content
/// on its own pages, and the elements above — in time that follows those elements, never the tree.
/// </summary>
/// <remarks>
/// <para>
/// <b>Bounds.</b> The walk enters each indirect element once, by number — a tree that loops, or lists an element under two
/// parents, ends after as many elements as the file has objects —, and takes the kids of an array that is an object of its
/// own once, under the element that names it first; an array met again is told by its number, unread. A page, a node of a
/// tree, the catalog or a root listed as a kid is no element. The stack is explicit, never recursion, and holds an indirect
/// element by its number, read when it is entered, so that it follows the tree's depth and the widths along one path; each
/// element entered, kid taken, entry of the parent tree and element it names checks the operation's cancellation. An
/// element the parent tree names that the tree does not reach — as LiveCycle writes a widget's <c>Form</c> element — is
/// walked after the tree, from its topmost ancestor the tree does not reach either, each element climbed through once. No
/// page of the tree is read: where content lies is told by its page's number, which each part gives or leaves out; a
/// <c>/Pg</c> naming another object is read to tell a page the tree no longer holds, which every part leaves out.
/// </para>
/// <para>
/// <b>What it keeps.</b> Numbers and object numbers only, never an object read: a part whose document is opened again for
/// its copy — a new instance of the same file, its objects under the same numbers — reads what it writes from its own
/// instance. It holds a few numbers an element and a piece of content, and an object number an element the parent tree
/// lists, from the first part of its document copied to the last.
/// </para>
/// </remarks>
internal sealed class StructureIndex
{
    private static readonly PdfName K = PdfName.Get("K");
    private static readonly PdfName MarkedContentReference = PdfName.Get("MCR");
    private static readonly PdfName Obj = PdfName.Get("Obj");
    private static readonly PdfName ObjectReference = PdfName.Get("OBJR");
    private static readonly PdfName P = PdfName.Get("P");
    private static readonly PdfName ParentTree = PdfName.Get("ParentTree");
    private static readonly PdfName Pg = PdfName.Get("Pg");
    private static readonly PdfName S = PdfName.Get("S");
    private static readonly PdfName StructElem = PdfName.Get("StructElem");

    /// <summary>The elements the walk entered, in that order: the tree's, then those held outside it.</summary>
    private readonly List<Node> _nodes = [];

    /// <summary>The indirect elements the walk entered, and the root, by their numbers.</summary>
    private readonly HashSet<PdfObjectId> _walked = [];

    /// <summary>The content each page holds: the element that lists it and its place among that element's kids.</summary>
    private readonly Dictionary<PdfObjectId, List<Item>> _onPage = [];

    /// <summary>The content on no page the copy can name, which every part keeps.</summary>
    private readonly List<Item> _nowhere = [];

    /// <summary>The elements that list nothing, by the page they name.</summary>
    private readonly Dictionary<PdfObjectId, List<int>> _emptyOnPage = [];

    /// <summary>The elements that list nothing and name no page, which every part keeps.</summary>
    private readonly List<int> _emptyNowhere = [];

    /// <summary>The parent tree's entries, the first for each key, in the order the tree gives them.</summary>
    private readonly Dictionary<long, Entry> _entries = new(SeededComparer.Instance);

    /// <summary>
    /// The elements the parent tree names that hang from a structure root the catalog no longer names, and that root: an old
    /// tree an earlier save left behind, which no part writes.
    /// </summary>
    private readonly HashSet<PdfObjectId> _stale = [];

    private StructureIndex()
    {
    }

    /// <summary>Gets how many elements the walk entered.</summary>
    public int Count => _nodes.Count;

    /// <summary>
    /// Gets how many kids, or arrays of kids, the walk left out: met already, under another parent or above themselves, or
    /// neither an element nor content.
    /// </summary>
    public int Repaired { get; private set; }

    /// <summary>Gets how many pieces of content lie on a page: each part that does not give the page leaves them out.</summary>
    public int PageItems { get; private set; }

    /// <summary>Gets the content on no page the copy can name, which every part keeps.</summary>
    public IReadOnlyList<Item> ContentNowhere => _nowhere;

    /// <summary>Gets the elements that list nothing and name no page, which every part keeps.</summary>
    public IReadOnlyList<int> EmptyNowhere => _emptyNowhere;

    /// <summary>
    /// Walks the structure tree <paramref name="catalog"/> names, and the elements its parent tree names that it does not
    /// reach, reading through <paramref name="copier"/>.
    /// </summary>
    /// <param name="copier">The copier of the first part that gives the document, which reads its objects.</param>
    /// <param name="catalog">The document's catalog, which names a structure tree.</param>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">The reader's guard cut a read.</exception>
    public static StructureIndex Build(PdfObjectCopier copier, PdfDictionary catalog)
    {
        var raw = catalog.GetRaw(PdfName.StructTreeRoot);
        var index = new StructureIndex();
        new Walk(index, copier, RootId(raw)).Run(raw.AsDictionary()!);
        return index;
    }

    /// <summary>Gives the number of the structure root <paramref name="raw"/> names; default for one written directly, which no object has.</summary>
    internal static PdfObjectId RootId(PdfObject? raw) => raw is PdfReference reference ? reference.Target() : default;

    /// <summary>Gets the number of element <paramref name="node"/>; default for one written directly in another.</summary>
    public PdfObjectId IdOf(int node) => _nodes[node].Id;

    /// <summary>Gets the element that lists <paramref name="node"/> first; -1 for one the root lists, or one held outside the tree.</summary>
    public int ParentOf(int node) => _nodes[node].Parent;

    /// <summary>Gets where <paramref name="node"/> stands among its parent's kids, as the parent lists them.</summary>
    public int AtOf(int node) => _nodes[node].At;

    /// <summary>Gets a value indicating whether <paramref name="node"/> is held outside the tree, as a root of its own.</summary>
    public bool IsDetached(int node) => _nodes[node].Detached;

    /// <summary>Gets a value indicating whether <paramref name="node"/> lists its kids in an array, rather than giving one kid instead.</summary>
    public bool IsListed(int node) => _nodes[node].Listed;

    /// <summary>Gets a value indicating whether object <paramref name="id"/> is an indirect element the walk entered, or the root.</summary>
    public bool Walked(PdfObjectId id) => _walked.Contains(id);

    /// <summary>Gets the content on page <paramref name="page"/>.</summary>
    public IReadOnlyList<Item> ContentOn(PdfObjectId page) => _onPage.TryGetValue(page, out var items) ? items : [];

    /// <summary>Gets the elements that list nothing and name page <paramref name="page"/>.</summary>
    public IReadOnlyList<int> EmptyOn(PdfObjectId page) => _emptyOnPage.TryGetValue(page, out var nodes) ? nodes : [];

    /// <summary>Gives the parent tree's entry for <paramref name="key"/>, the first the tree gives.</summary>
    public bool TryGetEntry(long key, out Entry entry) => _entries.TryGetValue(key, out entry);

    /// <summary>
    /// Gets a value indicating whether object <paramref name="id"/> is an element of a structure tree the catalog no longer
    /// names, or its root, that the parent tree names: one no part writes, which an entry it names reads as null.
    /// </summary>
    public bool IsStale(PdfObjectId id) => _stale.Contains(id);

    private void Add(PdfObjectId page, Item item)
    {
        if (page == default)
        {
            _nowhere.Add(item);
            return;
        }

        if (!_onPage.TryGetValue(page, out var items))
        {
            _onPage.Add(page, items = []);
        }

        items.Add(item);
        PageItems++;
    }

    private void AddEmpty(PdfObjectId page, int node)
    {
        if (page == default)
        {
            _emptyNowhere.Add(node);
            return;
        }

        if (!_emptyOnPage.TryGetValue(page, out var nodes))
        {
            _emptyOnPage.Add(page, nodes = []);
        }

        nodes.Add(node);
    }

    /// <summary>One piece of content: the element that lists it, and its place among that element's kids.</summary>
    public readonly record struct Item(int Node, int At);

    /// <summary>
    /// An entry of the parent tree: its rank in the order the tree gives them; the object its value refers to, the one a
    /// chain of references ends at, default for a value written directly; and what the value names — the elements of an
    /// array, each by the number its item refers to (default for an item that refers to none), or one element by
    /// <see cref="Shared"/>.
    /// </summary>
    public readonly record struct Entry(int Rank, PdfObjectId Shared, PdfObjectId[]? Items);

    private record struct Node(PdfObjectId Id, int Parent, int At, bool Detached)
    {
        public bool Listed { get; set; }
    }

    /// <summary>Where a <c>/Pg</c> places content: nowhere it names, on a page, or on what is no page.</summary>
    private enum Kind
    {
        None,
        Page,
        Unknown,
    }

    /// <summary>What a kid of an element is.</summary>
    private enum Kid
    {
        Content,
        Element,
        Other,
    }

    private readonly record struct Where(Kind Kind, PdfObjectId Page)
    {
        public static Where None => default;

        /// <summary>Gets the page that holds what lies here; default where it lies on none, which every part keeps.</summary>
        public PdfObjectId Holder => Kind == Kind.Page ? Page : default;
    }

    /// <summary>An element to enter: one written directly, or an indirect one by its number.</summary>
    private readonly record struct Pending(PdfDictionary? Direct, PdfObjectId Id, int Parent, int At, bool Detached);

    /// <summary>The walk that builds an index: the tree, then the parent tree, then the elements it alone names.</summary>
    private sealed class Walk(StructureIndex index, PdfObjectCopier copier, PdfObjectId rootId)
    {
        /// <summary>The indirect elements entered or to enter, and the root: the index's own set.</summary>
        private readonly HashSet<PdfObjectId> _visited = index._walked;
        private readonly HashSet<PdfObjectId> _arrays = [];
        private readonly Stack<Pending> _pending = new();
        private readonly List<PdfObject> _scratch = [];

        /// <summary>The elements the parent tree names that the tree does not reach, once each, in the tree's order.</summary>
        private readonly List<PdfObjectId> _candidates = [];
        private readonly HashSet<PdfObjectId> _listed = [];

        /// <summary>
        /// The elements of each array of the parent tree that is an object of its own, read once, by the number an entry names,
        /// as each part's copy keys the array it writes.
        /// </summary>
        private readonly Dictionary<PdfObjectId, PdfObjectId[]?> _values = [];

        /// <summary>
        /// What each object a kid refers to that is no element was told the first time — content and where it lies, or neither —,
        /// so that one listed again is not read again, however often the reader's cache lets go of it.
        /// </summary>
        private readonly Dictionary<PdfObjectId, (Kid Kid, Where Own)> _told = [];

        /// <summary>Where each object a <c>/Pg</c> names that is no page of the tree places content, read once.</summary>
        private readonly Dictionary<PdfObjectId, Where> _pagesNamed = [];

        /// <summary>The page each annotation an object reference names says it is on, read once.</summary>
        private readonly Dictionary<PdfObjectId, Where> _annotations = [];

        /// <summary>
        /// The object each chain of references an entry of the parent tree or an element's <c>/P</c> starts ends at: a valid
        /// file writes none, an object's value never being a reference (ISO 32000-1, 7.3.10), and each link is read once.
        /// </summary>
        private readonly ChainEnds _ends = new();

        public void Run(PdfDictionary root)
        {
            if (rootId != default)
            {
                _ = _visited.Add(rootId);
            }

            _ = PushKids(root, -1, Where.None, root: true);
            Drain();

            var reader = new ParentTreeReader(this);
            NumberTree.Read(root.GetRaw(ParentTree), ref reader);

            // Then the elements the parent tree names that the tree does not reach, each from its topmost ancestor the tree does
            // not reach either, once the tree has claimed its own.
            var climbed = new HashSet<PdfObjectId>();
            var stale = index._stale;
            var chain = new List<PdfObjectId>();

            foreach (var candidate in _candidates)
            {
                // One a climb before it reached is walked already.
                if (_visited.Contains(candidate))
                {
                    continue;
                }

                copier.Check();

                if (IsElement(candidate) && Topmost(candidate, climbed, stale, chain) is var top && top != default)
                {
                    Detach(top);
                    Detach(candidate);
                }
            }
        }

        /// <summary>Takes one entry of the parent tree, and lists the elements it names that the tree does not reach.</summary>
        public void Entry(long key, PdfObject value)
        {
            copier.Check();

            if (value is PdfReference reference)
            {
                // An object entries share, as an array of elements keys share, is read once, whatever the number of keys: by
                // the object a chain of references ends at, which holds what the entry names, read below, so that following
                // the chain reads nothing more and a later chain that leads to it reads nothing.
                var id = _ends.Of(reference);

                if (!_values.TryGetValue(id, out var items))
                {
                    if (copier.Read(id) is PdfArray array)
                    {
                        items = Elements(array);
                    }
                    else
                    {
                        List(id);
                    }

                    _values.Add(id, items);
                }

                _ = index._entries.TryAdd(key, new Entry(index._entries.Count, id, items));
                return;
            }

            _ = index._entries.TryAdd(key, new Entry(index._entries.Count, default, value is PdfArray direct ? Elements(direct) : null));
        }

        /// <summary>Gives the element each item of <paramref name="array"/> refers to, and lists those the tree does not reach.</summary>
        private PdfObjectId[] Elements(PdfArray array)
        {
            var items = new PdfObjectId[array.Count];

            for (var i = 0; i < items.Length; i++)
            {
                if (array[i] is not PdfReference reference)
                {
                    continue;
                }

                // An element the walks entered is told by its number, unread; any other, by the object its chain ends at, as
                // an entry naming one element is: a read, the token checked before it.
                PdfObjectId id;

                if (_visited.Contains(reference.Id))
                {
                    id = reference.Id;
                }
                else
                {
                    copier.Check();
                    id = _ends.Of(reference);
                }

                List(id);
                items[i] = id;
            }

            return items;
        }

        private void List(PdfObjectId id)
        {
            if (!_visited.Contains(id) && _listed.Add(id))
            {
                _candidates.Add(id);
            }
        }

        /// <summary>Walks <paramref name="id"/>, an element the walk did not enter yet, as a root of its own, held outside the tree.</summary>
        private void Detach(PdfObjectId id)
        {
            if (!_visited.Add(id))
            {
                return;
            }

            _pending.Push(new Pending(null, id, -1, -1, Detached: true));
            Drain();
        }

        /// <summary>
        /// Gives the topmost element above <paramref name="id"/>, through <c>/P</c> — to the element a walk entered by the number
        /// written, else to the object a chain of references ends at —, that no walk entered: each element is climbed through once in the whole walk, so that the climbs cost the
        /// elements, not the elements times their depth. Default where the climb ends at a structure root other than the
        /// document's, or at an element an earlier climb found ends there: the element is taken for one of a tree the catalog
        /// no longer names, which an earlier save left behind — whose keys no page holds, in the files that have one —, and
        /// left out; a key the copy keeps that names it holds null there, which the part reports (<see cref="IsStale"/>).
        /// <paramref name="stale"/> keeps those elements, and the root, for the climbs after.
        /// </summary>
        private PdfObjectId Topmost(PdfObjectId id, HashSet<PdfObjectId> climbed, HashSet<PdfObjectId> stale, List<PdfObjectId> chain)
        {
            if (stale.Contains(id))
            {
                return default;
            }

            var top = id;
            var foreign = false;
            chain.Clear();
            chain.Add(id);
            _ = climbed.Add(id);

            while (((PdfDictionary)copier.Read(top)).GetRaw(P) is PdfReference parent)
            {
                copier.Check();
                var above = _visited.Contains(parent.Id) ? parent.Id : _ends.Of(parent);

                if (_visited.Contains(above))
                {
                    break;
                }

                if (stale.Contains(above))
                {
                    foreign = true;
                    break;
                }

                if (!climbed.Add(above))
                {
                    break;
                }

                if (!IsElement(above))
                {
                    foreign = copier.Read(above) is PdfDictionary other && other.GetName(PdfName.Type) == PdfName.StructTreeRoot;
                    chain.Add(above);
                    break;
                }

                chain.Add(above);
                top = above;
            }

            if (!foreign)
            {
                return top;
            }

            foreach (var climbedThrough in chain)
            {
                _ = stale.Add(climbedThrough);
            }

            return default;
        }

        /// <summary>Tells whether object <paramref name="id"/> is a structure element, as a kid is told one.</summary>
        private bool IsElement(PdfObjectId id) => copier.Read(id) is PdfDictionary element && Structural(element) && !copier.IsPage(id);

        /// <summary>Enters the elements on the stack and those below them.</summary>
        private void Drain()
        {
            while (_pending.TryPop(out var item))
            {
                copier.Check();

                // The stack holds an indirect element by its number, read again here, so that what it holds follows the tree's
                // depth rather than its width.
                var element = item.Direct ?? (PdfDictionary)copier.Read(item.Id);
                var where = PlaceOf(element.GetRaw(Pg));
                var node = index._nodes.Count;
                index._nodes.Add(new Node(item.Id, item.Parent, item.At, item.Detached));

                // An element whose kids are all broken is one with no kids: it lives as one does.
                if (!PushKids(element, node, where, root: false))
                {
                    index.AddEmpty(where.Holder, node);
                }
            }
        }

        /// <summary>
        /// Takes the kids of <paramref name="element"/>: content noted with the page it lies on, an element pushed to be entered
        /// — an indirect one only the first time it is met, and by its number —, what is neither counted.
        /// </summary>
        /// <returns>Whether the element lists content or an element.</returns>
        private bool PushKids(PdfDictionary element, int node, Where where, bool root)
        {
            // An array of kids another element names already, or this one above itself: the element has none. It is told by
            // its number before it is read, as only arrays are noted.
            if (element.GetRaw(K) is PdfReference { Id: var named } && _arrays.Contains(named))
            {
                index.Repaired++;
                return false;
            }

            var kids = Kids(element, out var container, out var listed);

            if (container != default)
            {
                _ = _arrays.Add(container);
            }

            if (listed && !root)
            {
                var entered = index._nodes[node];
                entered.Listed = true;
                index._nodes[node] = entered;
            }

            var start = _pending.Count;
            var hasKids = false;

            for (var at = 0; at < kids.Count; at++)
            {
                copier.Check();
                var kid = kids[at];

                // An element entered already, or the root, is told by its number, unread: the cache may have let go of it.
                if (kid is PdfReference { Id: var met } && _visited.Contains(met))
                {
                    index.Repaired++;
                    continue;
                }

                switch (Classify(kid, root, out var dictionary, out var own))
                {
                    case Kid.Content:
                        // On the page it names, or, naming none, on the element's.
                        hasKids = true;
                        index.Add((own.Kind == Kind.None ? where : own).Holder, new Item(node, at));
                        break;
                    case Kid.Element when kid is PdfReference { Id: var id }:
                        _ = _visited.Add(id);
                        hasKids = true;
                        _pending.Push(new Pending(null, id, node, at, Detached: false));
                        break;
                    case Kid.Element:
                        hasKids = true;
                        _pending.Push(new Pending(dictionary, default, node, at, Detached: false));
                        break;
                    default:
                        index.Repaired++;
                        break;
                }
            }

            // Pushed in the order met, entered from the last: reversed, the first kid is entered first.
            Reverse(_pending, start);
            return hasKids;
        }

        /// <summary>
        /// Classifies <paramref name="kid"/>: content, with the place its own <c>/Pg</c> gives in <paramref name="own"/> — a
        /// marked content identifier names none —, an element, or what is neither. The root's kids are elements only.
        /// </summary>
        private Kid Classify(PdfObject kid, bool root, out PdfDictionary? element, out Where own)
        {
            Kid told;

            if (kid is not PdfReference { Id: var id })
            {
                told = Tell(kid, default, out element, out own);
            }
            else if (_told.TryGetValue(id, out var known))
            {
                (told, own) = known;
                element = null;
            }
            else
            {
                told = Tell(copier.Read(id), id, out element, out own);

                if (told != Kid.Element)
                {
                    _told.Add(id, (told, own));
                }
            }

            return root && told != Kid.Element ? Kid.Other : told;
        }

        /// <summary>Tells what <paramref name="value"/>, the kid itself or the object <paramref name="id"/> it refers to, is.</summary>
        private Kid Tell(PdfObject value, PdfObjectId id, out PdfDictionary? element, out Where own)
        {
            element = value as PdfDictionary;
            own = Where.None;

            switch (value)
            {
                case PdfInteger:
                    return Kid.Content;
                case PdfDictionary dictionary when dictionary.GetName(PdfName.Type) == MarkedContentReference:
                    own = PlaceOf(dictionary.GetRaw(Pg));
                    return Kid.Content;
                case PdfDictionary dictionary when dictionary.GetName(PdfName.Type) == ObjectReference:
                    own = ObjectPlace(dictionary);
                    return Kid.Content;
                case PdfDictionary dictionary when !Structural(dictionary):
                    // A page, a node of a tree, the catalog or a root is no element: copied as one, it would carry what it leads to.
                    // Each names another type, or, untyped, no structure type, which an element always does.
                    return Kid.Other;
                case PdfDictionary:
                    return id != default && copier.IsPage(id) ? Kid.Other : Kid.Element;
                default:
                    return Kid.Other;
            }
        }

        /// <summary>The page an object reference names: its own <c>/Pg</c>, or the page its object, an annotation, says it is on.</summary>
        private Where ObjectPlace(PdfDictionary reference)
        {
            var own = PlaceOf(reference.GetRaw(Pg));

            if (own.Kind != Kind.None || reference.GetRaw(Obj) is not PdfReference target)
            {
                return own;
            }

            // An annotation many references name is read once.
            if (!_annotations.TryGetValue(target.Id, out var place))
            {
                place = copier.Read(target.Id) is PdfDictionary annotation && annotation.GetRaw(P) is PdfReference page
                    ? PlaceOf(page)
                    : Where.None;
                _annotations.Add(target.Id, place);
            }

            return place;
        }

        /// <summary>
        /// Where <paramref name="raw"/>, a <c>/Pg</c>, places content: on a page of the tree, which a part gives or leaves out;
        /// on a page dictionary the tree no longer holds, which every part leaves out, as the copy must not reach it; on what
        /// is no page, or nowhere, which every part keeps.
        /// </summary>
        private Where PlaceOf(PdfObject? raw)
        {
            if (raw is not PdfReference { Id: var id })
            {
                return raw is null ? Where.None : new Where(Kind.Unknown, default);
            }

            if (copier.IsPage(id))
            {
                return new Where(Kind.Page, id);
            }

            // What is no page of the tree, many elements and items may name: it is read once.
            if (!_pagesNamed.TryGetValue(id, out var place))
            {
                place = IsPage(copier.Read(id)) ? new Where(Kind.Page, id) : new Where(Kind.Unknown, default);
                _pagesNamed.Add(id, place);
            }

            return place;
        }

        private static bool IsPage(PdfObject value) => value is PdfDictionary dictionary && dictionary.GetName(PdfName.Type) == PdfName.Page;

        /// <summary>
        /// The kids of an element as it writes them: an array's items, or the one value it gives instead; in a list each call
        /// fills anew, read before the next. <paramref name="container"/> is the number of the array when it is an object of
        /// its own; <paramref name="listed"/> tells an array from the one value.
        /// </summary>
        private List<PdfObject> Kids(PdfDictionary element, out PdfObjectId container, out bool listed)
        {
            _scratch.Clear();
            container = default;
            listed = false;
            var raw = element.GetRaw(K);

            switch (raw is PdfReference reference ? copier.Read(reference.Id) : raw)
            {
                case PdfArray array:
                    container = raw is PdfReference { Id: var id } ? id : default;
                    listed = true;
                    _scratch.AddRange(array);
                    break;
                case null or PdfNull:
                    break;
                default:
                    _scratch.Add(raw!);
                    break;
            }

            return _scratch;
        }
    }

    /// <summary>
    /// Tells whether <paramref name="dictionary"/> may be a structure element: of type <c>/StructElem</c>, or of none and
    /// naming a structure type, as an element always does.
    /// </summary>
    internal static bool Structural(PdfDictionary dictionary) =>
        dictionary.GetName(PdfName.Type) is { } type ? type == StructElem : dictionary.ContainsKey(S);

    private static void Reverse<TItem>(Stack<TItem> stack, int start)
    {
        var count = stack.Count - start;

        if (count < 2)
        {
            return;
        }

        var items = new TItem[count];

        for (var i = 0; i < count; i++)
        {
            items[i] = stack.Pop();
        }

        foreach (var item in items)
        {
            stack.Push(item);
        }
    }

    /// <summary>Hands the entries of the parent tree to the walk.</summary>
    private readonly struct ParentTreeReader(Walk walk) : NumberTree.IVisitor
    {
        public bool Visit(long key, PdfObject value)
        {
            walk.Entry(key, value);
            return true;
        }
    }
}
