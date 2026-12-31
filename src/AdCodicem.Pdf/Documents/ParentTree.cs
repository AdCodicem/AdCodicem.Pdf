using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The parent tree of a document's structure (ISO 32000-1, 14.7.4.4), a number tree, looked into and added to where it is: one entry is found, or
/// added after the last, by what is on the way to it, however many the tree has.
/// </summary>
/// <remarks>
/// An entry is looked for by the <c>/Limits</c> of the nodes and the order of the keys. Where they do not lead to it, which no valid tree does, the
/// nodes are looked through in turn, up to <see cref="MaxLooked"/> of them and of their entries. What is on the way to the last entry is read when
/// the tree is opened: what adds one reads nothing more, so that nothing refuses it once an edit began.
/// </remarks>
internal sealed class ParentTree
{
    /// <summary>The most nodes on the way to an entry. A balanced tree of as many levels has more entries than a file has bytes; past it, a leaf is added below the root.</summary>
    private const int MaxDepth = 64;

    /// <summary>The most nodes and entries looked through for one that is not where the tree says: a valid tree is never looked through.</summary>
    private const int MaxLooked = 1 << 16;

    private readonly PdfDocument _document;
    private readonly Node _root;
    private readonly Node _last;

    /// <summary>The least and the largest key of the last leaf.</summary>
    private readonly (long First, long Last)? _range;

    /// <summary>Opens the tree at <paramref name="root"/>, as its holder has it; null, or what is no tree, for one with no entry.</summary>
    public ParentTree(PdfDocument document, PdfObject? root)
    {
        _document = document;
        _root = new Node(root, root.AsDictionary() ?? new PdfDictionary(1), null, 0);
        _last = _root;
        var passed = 0;

        for (var depth = 0; LastOf(_last, ref passed) is { } next; depth++)
        {
            if (depth == MaxDepth)
            {
                _last = _root;
                break;
            }

            _last = next;
        }

        var largest = -1L;

        for (var node = _last; node is not null; node = node.Parent)
        {
            // A limit larger than what any integer of a file is says nothing.
            largest = Math.Max(largest, node.Upper is { } upper && upper < int.MaxValue ? upper : -1);
        }

        if (_last.Pairs is { } pairs)
        {
            for (var at = 0; at + 1 < pairs.Count; at += 2)
            {
                if (pairs[at].AsInteger() is { } key)
                {
                    _range = _range is var (first, last) ? (Math.Min(first, key), Math.Max(last, key)) : (key, key);
                }
            }
        }

        Largest = Math.Max(largest, _range?.Last ?? -1);
    }

    /// <summary>Gives the last kid of <paramref name="node"/> that is a node: a file cut short may lack those after it.</summary>
    /// <param name="node">The node.</param>
    /// <param name="passed">How many that are none were passed over on the way, up to <see cref="MaxLooked"/>.</param>
    private static Node? LastOf(Node node, ref int passed)
    {
        for (var at = (node.Kids?.Count ?? 0) - 1; at >= 0 && passed < MaxLooked; at--, passed++)
        {
            if (node.Kids![at].AsDictionary() is { } kid)
            {
                return new Node(node.Kids[at], kid, node, at);
            }
        }

        return null;
    }

    /// <summary>Tells whether <paramref name="id"/>, an object of another kind too, is among those adding an entry writes.</summary>
    public bool Writes(PdfObjectId id)
    {
        for (var node = _last; node is not null; node = node.Parent)
        {
            if ((node.Held as PdfReference)?.Target() == id)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Gets the largest key of the tree, -1 for none.</summary>
    public long Largest { get; }

    /// <summary>Gives the value of <paramref name="key"/>, unresolved; null for none.</summary>
    public PdfObject? Find(long key) => Locate(key) is var (node, at) ? node.Pairs![at + 1] : null;

    /// <summary>Adds an entry after the last, <paramref name="key"/> being larger than <see cref="Largest"/>.</summary>
    /// <returns>The root, to be written in its holder; null where it is an object, which was written.</returns>
    public PdfDictionary? Append(long key, PdfObject value)
    {
        if (_last is { Kids: null, Pairs.Count: >= 2 * NumberTree.LeafSize })
        {
            var (first, last) = _range ?? (0, key - 1);

            if (_last.Parent is { } parent)
            {
                return Below(parent, Leaf(key, value), key);
            }

            // A root that holds the entries, as most do however many they are: they stay in one leaf, written nowhere again.
            var held = new PdfDictionary(2);
            held.Set(NumberTree.Limits, Range(first, last));
            held.Set(NumberTree.Nums, _root.Dictionary.GetRaw(NumberTree.Nums)!);
            var changed = _root.Dictionary.Clone();
            _ = changed.Remove(NumberTree.Nums);
            changed.Set(PdfName.Kids, new PdfArray([_document.AddObject(held), Leaf(key, value)]));
            return Write(_root, changed, null);
        }

        // A node of kids whose last is none, or that lead too deep.
        if (_last.Kids is not null)
        {
            return Below(_last, Leaf(key, value), key);
        }

        var entries = _last.Pairs?.Clone() ?? new PdfArray(2);

        // A key with no value after it would take the one added for its own.
        if (entries.Count % 2 != 0)
        {
            entries.RemoveAt(entries.Count - 1);
        }

        entries.Add(PdfInteger.Create(key));
        entries.Add(value);
        var leaf = _last.Dictionary.Clone();
        leaf.Set(NumberTree.Nums, entries);

        if (_last.Parent is not null)
        {
            leaf.Set(NumberTree.Limits, Range(_range?.First ?? key, key));
        }

        return Write(_last, leaf, key);
    }

    /// <summary>Takes the entry of <paramref name="key"/> out, where there is one.</summary>
    /// <returns>What <see cref="Append"/> gives.</returns>
    public PdfDictionary? Remove(long key)
    {
        if (Locate(key) is not var (node, at))
        {
            return null;
        }

        var entries = node.Pairs!.Clone();
        entries.RemoveAt(at + 1);
        entries.RemoveAt(at);
        var leaf = node.Dictionary.Clone();
        leaf.Set(NumberTree.Nums, entries);
        return Write(node, leaf, null);
    }

    private static PdfArray Range(long first, long last) => new([PdfInteger.Create(first), PdfInteger.Create(last)]);

    private PdfReference Leaf(long key, PdfObject value)
    {
        var leaf = new PdfDictionary(2);
        leaf.Set(NumberTree.Limits, Range(key, key));
        leaf.Set(NumberTree.Nums, new PdfArray([PdfInteger.Create(key), value]));
        return _document.AddObject(leaf);
    }

    private PdfDictionary? Below(Node node, PdfReference leaf, long key)
    {
        var kids = node.Kids!.Clone();
        kids.Add(leaf);
        var changed = node.Dictionary.Clone();
        changed.Set(PdfName.Kids, kids);
        Widen(node, changed, key);
        return Write(node, changed, key);
    }

    /// <summary>Has the limits of a node, where it gives some, reach <paramref name="key"/>.</summary>
    private static void Widen(Node node, PdfDictionary changed, long key)
    {
        if (node.Parent is not null && node.Upper < key && node.Dictionary.GetArray(NumberTree.Limits) is { } limits)
        {
            changed.Set(NumberTree.Limits, new PdfArray([limits[0], PdfInteger.Create(key)]));
        }
    }

    /// <summary>
    /// Writes <paramref name="changed"/> in place of <paramref name="node"/>, and what above it changes with it: what holds it directly, and the limits
    /// a <paramref name="key"/> added is past.
    /// </summary>
    private PdfDictionary? Write(Node node, PdfDictionary changed, long? key)
    {
        for (var (at, written) = (node, changed); ;)
        {
            var isObject = at.Held is PdfReference;

            if (isObject)
            {
                _document.SetObject(((PdfReference)at.Held!).Target(), written);
            }

            if (at.Parent is not { } parent)
            {
                return isObject ? null : written;
            }

            var above = parent.Dictionary.Clone();

            if (!isObject)
            {
                var kids = parent.Kids!.Clone();
                kids.RemoveAt(at.Kid);
                kids.Insert(at.Kid, written);
                above.Set(PdfName.Kids, kids);
            }

            if (key is { } added)
            {
                Widen(parent, above, added);
            }

            (at, written) = (parent, above);
        }
    }

    /// <summary>Gives the node that has <paramref name="key"/>, and where among its entries; null for none.</summary>
    private (Node Node, int At)? Locate(long key)
    {
        var node = _root;

        for (var depth = 0; depth < MaxDepth; depth++)
        {
            if (node.Pairs is { } pairs && Sorted(pairs.Count / 2, at => pairs[2 * at].AsInteger(), key) is { } pair && pairs[2 * pair].AsInteger() == key)
            {
                return (node, 2 * pair);
            }

            if (node.Kids is not { } kids
                || Sorted(kids.Count, at => new Node(kids[at], kids[at].AsDictionary() ?? new PdfDictionary(0), node, at).Lower, key) is not { } kid
                || kids[kid].AsDictionary() is not { } next)
            {
                break;
            }

            node = new Node(kids[kid], next, node, kid);
        }

        return Look(key);
    }

    /// <summary>Gives the last of <paramref name="count"/> values in order that is not past <paramref name="key"/>; null for none.</summary>
    private static int? Sorted(int count, Func<int, long?> valueAt, long key)
    {
        var (low, high) = (0, count - 1);

        while (low <= high)
        {
            var middle = (low + high) / 2;

            if (valueAt(middle) is not { } value)
            {
                return null;
            }

            if (value <= key)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return high < 0 ? null : high;
    }

    /// <summary>Looks for <paramref name="key"/> through the nodes, whatever they say of themselves.</summary>
    private (Node Node, int At)? Look(long key)
    {
        var pending = new Queue<Node>();
        pending.Enqueue(_root);
        var (looked, known) = (0, 1);

        while (pending.TryDequeue(out var node))
        {
            var pairs = node.Pairs;

            for (var at = 0; at + 1 < pairs?.Count; at += 2)
            {
                if (++looked > MaxLooked)
                {
                    return null;
                }

                if (pairs[at].AsInteger() == key)
                {
                    return (node, at);
                }
            }

            for (var at = 0; at < node.Kids?.Count && known < MaxLooked; at++, known++)
            {
                if (node.Kids[at].AsDictionary() is { } kid)
                {
                    pending.Enqueue(new Node(node.Kids[at], kid, node, at));
                }
            }
        }

        return null;
    }

    /// <summary>A node of the tree.</summary>
    /// <param name="Held">What its holder has for it.</param>
    /// <param name="Dictionary">What it is.</param>
    /// <param name="Parent">The node that holds it; null for the root.</param>
    /// <param name="Kid">Its place among the kids of that one.</param>
    private sealed record Node(PdfObject? Held, PdfDictionary Dictionary, Node? Parent, int Kid)
    {
        /// <summary>Gets its kids, one at least; null for a leaf.</summary>
        public PdfArray? Kids { get; } = Dictionary.GetArray(PdfName.Kids) is { Count: > 0 } kids ? kids : null;

        public PdfArray? Pairs { get; } = Dictionary.GetArray(NumberTree.Nums);

        public long? Lower => Dictionary.GetArray(NumberTree.Limits) is { Count: 2 } limits ? limits[0].AsInteger() : null;

        public long? Upper => Dictionary.GetArray(NumberTree.Limits) is { Count: 2 } limits ? limits[1].AsInteger() : null;
    }
}
