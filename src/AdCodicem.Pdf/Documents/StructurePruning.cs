using System.Runtime.InteropServices;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Takes out of the logical structure what the document no longer shows: marked content nothing is left of, annotations and XObjects removed. The elements that leaves empty
/// go, up to the first that holds something else, and the parent tree and the tree of identifiers follow.
/// </summary>
/// <remarks>
/// The tree is walked once, down from its root, with no recursion, each element once however many list it: an element says what it holds, and the parent tree of a file may not
/// agree. An element that held nothing already stays, as does what holds one.
/// </remarks>
/// <param name="document">The document.</param>
/// <param name="content">What nothing is left of: the number of the page's object, or of the form's, and that of the marked content.</param>
/// <param name="objects">The numbers of the annotations and the XObjects removed.</param>
/// <param name="keys">Their keys in the parent tree (<c>/StructParent</c>, <c>/StructParents</c>).</param>
/// <param name="weigh">Weighs what is gone through again.</param>
internal sealed class StructurePruning(PdfDocument document, HashSet<(long Holder, int Mark)> content, HashSet<int> objects, HashSet<long> keys, Action<long> weigh)
{
    private const int EntryCost = 16;

    private static readonly PdfName Annot = PdfName.Get("Annot");
    private static readonly PdfName Link = PdfName.Get("Link");
    private static readonly PdfName S = PdfName.Get("S");
    private static readonly PdfName Span = PdfName.Get("Span");
    private static readonly PdfName K = PdfName.Get("K");
    private static readonly PdfName Pg = PdfName.Get("Pg");
    private static readonly PdfName Stm = PdfName.Get("Stm");
    private static readonly PdfName Obj = PdfName.Get("Obj");
    private static readonly PdfName Mcid = PdfName.Get("MCID");
    private static readonly PdfName Mcr = PdfName.Get("MCR");
    private static readonly PdfName Objr = PdfName.Get("OBJR");
    private static readonly PdfName StructParents = PdfName.Get("StructParents");
    private static readonly PdfName ParentTree = PdfName.Get("ParentTree");
    private static readonly PdfName IdTree = PdfName.Get("IDTree");
    private static readonly PdfName Limits = PdfName.Get("Limits");

    private readonly ChainEnds _ends = new();

    /// <summary>The elements walked, or being walked, by number.</summary>
    private readonly HashSet<int> _walked = new(SeededComparer.Instance);

    /// <summary>The elements removed.</summary>
    private readonly HashSet<int> _removed = new(SeededComparer.Instance);
    private readonly HashSet<int> _arrays = new(SeededComparer.Instance);

    /// <summary>The arrays of parents changed, each with the key it was changed for.</summary>
    private readonly HashSet<(long Key, int Array)> _parents = new(SeededComparer.Instance);

    /// <summary>
    /// Gets whether the parent tree keeps what it has for a key of what is removed where that is of something else, whose key an annotation brought from
    /// another document may have: the list of the content of a page or a form, or an element that held nothing removed.
    /// </summary>
    public bool KeepsOthers { get; init; }

    /// <summary>Gets the numbers of the elements that held one of the objects removed: those that hold something else in its place already, and those the walk finds.</summary>
    public HashSet<int> Emptied { get; init; } = new(SeededComparer.Instance);

    /// <summary>Gets how many references to content were taken out.</summary>
    public int Items { get; private set; }

    /// <summary>Gets how many elements were left empty, and removed.</summary>
    public int Elements { get; private set; }

    /// <summary>Takes it out.</summary>
    public void Run()
    {
        if ((content.Count == 0 && objects.Count == 0) || document.Trailer.GetRaw(PdfName.Root) is not PdfReference catalog
            || document.Catalog.GetRaw(PdfName.StructTreeRoot) is not { } raw || raw.AsDictionary() is not { } root)
        {
            return;
        }

        var place = new ObjectPlace(catalog.Target(), []).EndBelow(PdfName.StructTreeRoot, raw);

        if (Walk(root) is { } kids)
        {
            place.Edit(document, held => held.Set(K, kids), keepsCopy: true);
        }

        var marks = new Dictionary<long, HashSet<int>>(SeededComparer.Instance);

        foreach (var (holder, mark) in content)
        {
            if (DictionaryOf((int)holder).Get(StructParents).AsInteger() is { } key)
            {
                (CollectionsMarshal.GetValueRefOrAddDefault(marks, key, out _) ??= new HashSet<int>(SeededComparer.Instance)).Add(mark);
            }
        }

        if (marks.Count > 0 || keys.Count > 0)
        {
            EditTree(place.EndBelow(ParentTree, root.GetRaw(ParentTree)), root.GetRaw(ParentTree), NumberTree.Nums, (key, value) => ParentOf(key.AsInteger(), value, marks));
        }

        if (_removed.Count > 0)
        {
            EditTree(
                place.EndBelow(IdTree, root.GetRaw(IdTree)),
                root.GetRaw(IdTree),
                PdfName.Names,
                (_, value) => value is PdfReference element && _removed.Contains(_ends.Of(element).Number) ? null : value);
        }
    }

    private PdfDictionary? DictionaryOf(int number) => document.GetObject(number) switch
    {
        PdfStream stream => stream.Dictionary,
        var value => value as PdfDictionary,
    };

    /// <summary>Gives what the parent tree holds for a page, a form or an annotation once what was taken out is no element's; null for nothing.</summary>
    private PdfObject? ParentOf(long? key, PdfObject value, Dictionary<long, HashSet<int>> marks)
    {
        if (key is not { } known)
        {
            return value;
        }

        if (keys.Contains(known))
        {
            // It is read here, once for the key.
            weigh(EntryCost);

            if (!KeepsOthers || !IsOfAnother(value))
            {
                return null;
            }
        }

        if (!marks.TryGetValue(known, out var gone) || value.Resolve() is not PdfArray parents)
        {
            return value;
        }

        if (value is PdfReference named && !_parents.Add((known, _ends.Of(named).Number)))
        {
            return value;
        }

        weigh(parents.Count * (long)EntryCost);
        var left = parents.Clone();

        foreach (var mark in gone)
        {
            if (mark < left.Count)
            {
                left.Set(mark, PdfNull.Instance);
            }
        }

        if (value is not PdfReference reference)
        {
            return left;
        }

        document.SetObject(_ends.Of(reference), left);
        return value;
    }

    /// <summary>Tells whether what the parent tree holds is a list, or an element of the structure that held nothing removed.</summary>
    private bool IsOfAnother(PdfObject value) => value.Resolve() is PdfArray
        || (value is PdfReference element && _ends.Of(element).Number is var number && _walked.Contains(number) && !_removed.Contains(number) && !Emptied.Contains(number));

    /// <summary>Walks the elements below <paramref name="root"/>, and gives the kids it is left with; null where they are those it had.</summary>
    private PdfArray? Walk(PdfDictionary root)
    {
        var open = new Stack<Frame>();
        var top = Enter(root, id: null, raw: root, page: null);
        open.Push(top);

        while (true)
        {
            var frame = open.Peek();

            if (frame.TryNext(out var item))
            {
                if (Judge(item, frame) is { } entered)
                {
                    open.Push(entered);
                }

                continue;
            }

            _ = open.Pop();

            if (!open.TryPeek(out var outer))
            {
                return frame.Left is null ? null : new PdfArray(frame.Left);
            }

            Close(frame, outer);
        }
    }

    /// <summary>Tells <paramref name="outer"/> what became of an element it holds, all of whose kids were gone through.</summary>
    private void Close(Frame frame, Frame outer)
    {
        outer.HoldsObject |= frame.HoldsObject;
        outer.LostObject |= frame.LostObject;

        switch (frame.Left)
        {
            case null when !IsNoLonger(frame):
                outer.Keep(frame.Raw);
                break;
            case { Count: 0 }:
                Elements++;

                if (frame.Id is { } removed)
                {
                    _ = _removed.Add(removed.Number);

                    // What else names it, a bookmark or another element, names nothing now: what it said of the content goes with it.
                    if (document.Changes?.TryGet(removed.Number, out var change) == true && change.Kind == PdfChangeKind.Added)
                    {
                        // One of the session's leaves nothing in the file.
                        document.RemoveObject(removed);
                    }
                    else
                    {
                        document.SetObject(removed, PdfNull.Instance);
                    }
                }

                outer.Drop();
                break;
            case var left:
                var written = frame.Element.Clone();

                if (left is not null)
                {
                    written.Set(K, new PdfArray(left));
                }

                if (IsNoLonger(frame))
                {
                    written.Set(S, Span);
                }

                if (frame.Id is { } id)
                {
                    document.SetObject(id, written);
                    outer.Keep(frame.Raw);
                }
                else
                {
                    outer.Replace(written);
                }

                break;
        }
    }

    /// <summary>Tells whether an element was that of an annotation, and holds none any more, in itself or below: what is left of it is content that leads nowhere.</summary>
    private static bool IsNoLonger(Frame frame) =>
        frame is { LostObject: true, HoldsObject: false } && frame.Element.GetName(S) is { } type && (type == Link || type == Annot);

    /// <summary>Tells <paramref name="frame"/> whether it keeps <paramref name="item"/>, one of its kids; gives the element it is instead, where it is one to walk.</summary>
    private Frame? Judge(PdfObject item, Frame frame)
    {
        PdfObjectId? id = item is PdfReference reference ? _ends.Of(reference) : null;

        if (id is { } known && _walked.Contains(known.Number))
        {
            Decide(_removed.Contains(known.Number));
            return null;
        }

        switch (id is { } named ? document.GetObject(named) : item)
        {
            case PdfInteger mark:
                Take(frame.Page is { } page && Holds(page, mark));
                return null;
            case PdfDictionary dictionary when dictionary.GetName(PdfName.Type) is var type && (type == Mcr || type == Objr):
                var isObject = type == Objr;
                var isGone = isObject ? IsGone(dictionary.GetRaw(Obj)) : IsGone(dictionary.GetRaw(Stm)) || IsEmptied(dictionary, frame.Page);
                frame.LostObject |= isObject && isGone;
                frame.HoldsObject |= isObject && !isGone;
                Take(isGone);
                return null;
            case PdfDictionary element:
                if (id is { } entered)
                {
                    _ = _walked.Add(entered.Number);
                }

                return Enter(element, id, item, frame.Page);
            default:
                frame.Keep(item);
                return null;
        }

        void Take(bool isGone)
        {
            Items += isGone ? 1 : 0;

            if (isGone && frame.Id is { } holder)
            {
                _ = Emptied.Add(holder.Number);
            }

            Decide(isGone);
        }

        void Decide(bool isGone)
        {
            if (isGone)
            {
                frame.Drop();
            }
            else
            {
                frame.Keep(item);
            }
        }
    }

    private bool IsGone(PdfObject? named) => named is PdfReference reference && objects.Contains(_ends.Of(reference).Number);

    private bool IsEmptied(PdfDictionary reference, int? page) =>
        ((reference.GetRaw(Stm) ?? reference.GetRaw(Pg)) is PdfReference holder ? _ends.Of(holder).Number : page) is { } number
        && reference.Get(Mcid) is PdfInteger mark && Holds(number, mark);

    private bool Holds(int holder, PdfInteger mark) => mark.Value is >= 0 and <= int.MaxValue && content.Contains((holder, (int)mark.Value));

    private Frame Enter(PdfDictionary element, PdfObjectId? id, PdfObject raw, int? page)
    {
        var kids = element.GetRaw(K);
        var list = kids.AsArray();

        if (list is not null && kids is PdfReference shared && !_arrays.Add(_ends.Of(shared).Number))
        {
            weigh(list.Count * (long)EntryCost);
        }

        return new Frame(element, id, raw, element.GetRaw(Pg) is PdfReference own ? _ends.Of(own).Number : page, list ?? (kids is null ? [] : new PdfArray([kids])));
    }

    /// <summary>
    /// Changes the entries of the name or number tree at <paramref name="root"/>: <paramref name="change"/> gives what each key holds, null for a key taken out. A leaf left empty
    /// stays, under the limits it had, which searches read.
    /// </summary>
    /// <remarks>
    /// A node written in its parent's list, which ISO 32000 does not let it be but producers write, is changed there: the nodes of one object are gone through in the same order in
    /// it and in the copy that is written.
    /// </remarks>
    internal void EditTree(ObjectPlace root, PdfObject? raw, PdfName entries, Func<PdfObject, PdfObject, PdfObject?> change)
    {
        var met = new HashSet<int>(SeededComparer.Instance);
        var lists = new Dictionary<int, (PdfArray Left, bool IsSame)>(SeededComparer.Instance);
        var pending = new Stack<(ObjectPlace Place, PdfObject? Raw, bool IsList)>();
        pending.Push((root, raw, IsList: false));

        while (pending.TryPop(out var item))
        {
            // A list that several nodes name leads to the same ones.
            if (item.Raw is PdfReference && !met.Add(item.Place.Holder.Number))
            {
                continue;
            }

            var changes = new List<(int Node, PdfArray Left, bool IsOwn)>();
            var nodes = NodesIn(item.Raw?.Resolve(), item.IsList, (named, isList) => pending.Push((new ObjectPlace(_ends.Of(named), []), named, isList)));

            for (var at = 0; at < nodes.Count; at++)
            {
                if (EntriesLeft(nodes[at], entries, lists, change) is { } left)
                {
                    changes.Add((at, left, nodes[at].GetRaw(entries) is not PdfReference));
                }
            }

            if (changes.Count == 0)
            {
                continue;
            }

            if (item.IsList)
            {
                _ = item.Place.EditArray(document, Write, keepsCopy: true);
            }
            else
            {
                item.Place.Edit(document, Write, keepsCopy: true);
            }

            void Write(PdfObject held)
            {
                var copies = NodesIn(held, item.IsList, static (_, _) => { });

                foreach (var (node, left, isOwn) in changes)
                {
                    if (isOwn)
                    {
                        copies[node].Set(entries, left);
                    }

                    if (left.Count > 0 && copies[node].ContainsKey(Limits))
                    {
                        copies[node].Set(Limits, new PdfArray([left[0], left[^2]]));
                    }
                }
            }
        }
    }

    /// <summary>Gives the nodes of a tree written in <paramref name="held"/>, a node or a list of them, and says which objects these name.</summary>
    private List<PdfDictionary> NodesIn(PdfObject? held, bool isList, Action<PdfReference, bool> name)
    {
        var nodes = new List<PdfDictionary>();

        if (isList)
        {
            AddKids(held as PdfArray);
        }
        else if (held.AsDictionary() is { } node)
        {
            nodes.Add(node);
        }

        for (var at = 0; at < nodes.Count; at++)
        {
            if (nodes[at].GetRaw(PdfName.Kids) is PdfReference list)
            {
                name(list, true);
            }
            else
            {
                AddKids(nodes[at].GetRaw(PdfName.Kids) as PdfArray);
            }
        }

        return nodes;

        void AddKids(PdfArray? kids)
        {
            weigh((kids?.Count ?? 0) * (long)EntryCost);

            foreach (var kid in kids ?? [])
            {
                if (kid is PdfReference reference)
                {
                    name(reference, false);
                }
                else if (kid is PdfDictionary written)
                {
                    nodes.Add(written);
                }
            }
        }
    }

    /// <summary>Gives what is left of the entries of <paramref name="node"/>, once for a list that several name; null where they stay as they are, or it has none.</summary>
    private PdfArray? EntriesLeft(PdfDictionary node, PdfName entries, Dictionary<int, (PdfArray Left, bool IsSame)> lists, Func<PdfObject, PdfObject, PdfObject?> change)
    {
        if (node.GetArray(entries) is not { } pairs)
        {
            return null;
        }

        if (node.GetRaw(entries) is not PdfReference reference)
        {
            var own = Changed(pairs, change);
            return ReferenceEquals(own, pairs) ? null : own;
        }

        var id = _ends.Of(reference);

        if (!lists.TryGetValue(id.Number, out var list))
        {
            var left = Changed(pairs, change);
            list = (left, ReferenceEquals(left, pairs));
            lists.Add(id.Number, list);

            if (!list.IsSame)
            {
                document.SetObject(id, left);
            }
        }

        return list.IsSame ? null : list.Left;
    }

    /// <summary>Gives the entries of a leaf as <paramref name="change"/> has them: <paramref name="pairs"/> itself where it changes none.</summary>
    private PdfArray Changed(PdfArray pairs, Func<PdfObject, PdfObject, PdfObject?> change)
    {
        weigh(pairs.Count * (long)EntryCost);
        var left = new PdfArray(pairs.Count);
        var isSame = true;

        for (var at = 0; at + 1 < pairs.Count; at += 2)
        {
            var value = change(pairs[at], pairs[at + 1]);
            isSame &= ReferenceEquals(value, pairs[at + 1]);

            if (value is not null)
            {
                left.Add(pairs[at]);
                left.Add(value);
            }
        }

        return isSame ? pairs : left;
    }

    /// <summary>An element whose kids are gone through.</summary>
    /// <param name="element">The element.</param>
    /// <param name="id">Its object; null where it is written in what holds it.</param>
    /// <param name="raw">What names it there.</param>
    /// <param name="page">The number of the page its content is on; null where it does not say.</param>
    /// <param name="kids">Its kids.</param>
    private sealed class Frame(PdfDictionary element, PdfObjectId? id, PdfObject raw, int? page, PdfArray kids)
    {
        private int _next;

        public PdfDictionary Element => element;

        public PdfObjectId? Id => id;

        public PdfObject Raw => raw;

        public int? Page => page;

        /// <summary>Gets or sets a value indicating whether an annotation, or an XObject, it or an element below it held is removed.</summary>
        public bool LostObject { get; set; }

        /// <summary>Gets or sets a value indicating whether it, or an element below it, holds one that stays.</summary>
        public bool HoldsObject { get; set; }

        /// <summary>Gets the kids it is left with, once one was not kept.</summary>
        public List<PdfObject>? Left { get; private set; }

        public bool TryNext(out PdfObject item)
        {
            item = _next < kids.Count ? kids[_next] : PdfNull.Instance;
            return _next++ < kids.Count;
        }

        public void Keep(PdfObject item) => Left?.Add(item);

        public void Drop() => Left ??= [.. kids.Take(_next - 1)];

        public void Replace(PdfObject item)
        {
            Drop();
            Left!.Add(item);
        }
    }
}
