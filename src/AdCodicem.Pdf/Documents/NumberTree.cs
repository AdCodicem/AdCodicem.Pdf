using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Reads and builds number trees (ISO 32000-1, 7.9.7): the page labels (M06, slice 5) and a structure tree's parent tree
/// (slice 9).
/// </summary>
/// <remarks>
/// <para>
/// Reading walks the tree from its root with an explicit stack, left to right, so that the entries come in the order the
/// file writes them. Each object is entered once — a node, and a <c>/Kids</c> or <c>/Nums</c> array written as an object of
/// its own —, by the object a chain of references ends at: a tree whose kids loop, name one node twice, share one array of
/// kids or reach one node through many references is read in work and memory that follow the file's size, never its
/// square. A node written directly inside another is bounded by the parser's nesting depth
/// (<see cref="PdfReaderLimits.MaxNestingDepth"/>), so that no walk needs a depth of its own. A kid that is no
/// dictionary, and a key that is no integer, are passed over; <c>/Limits</c> is not read, since real trees write it wrong,
/// and what a duplicated key or keys out of order mean is the visitor's to say.
/// </para>
/// <para>
/// Building writes a balanced tree over entries sorted by key: one root holding them all when they are few, otherwise leaves
/// of at most <see cref="LeafSize"/> pairs under nodes of at most <see cref="FanOut"/> kids, each with its <c>/Limits</c>,
/// the root without, as the specification asks.
/// </para>
/// </remarks>
internal static class NumberTree
{
    /// <summary>The most pairs a leaf holds, and a root that holds every entry.</summary>
    public const int LeafSize = 64;

    /// <summary>The most kids a node holds.</summary>
    public const int FanOut = 64;

    /// <summary>A node's entries, keys and values in turn.</summary>
    internal static readonly PdfName Nums = PdfName.Get("Nums");

    internal static readonly PdfName Limits = PdfName.Get("Limits");

    /// <summary>Receives the entries of a tree, in the order the file writes them.</summary>
    internal interface IVisitor
    {
        /// <summary>Receives one entry: its key, and its value as the file writes it, a reference unresolved.</summary>
        /// <returns>Whether the walk goes on.</returns>
        bool Visit(long key, PdfObject value);
    }

    /// <summary>Places a node of a tree being built, other than the root, or a value its entries share.</summary>
    internal interface ISink
    {
        /// <summary>Places <paramref name="value"/> as an indirect object.</summary>
        /// <returns>The reference that what holds it writes.</returns>
        PdfReference Add(PdfObject value);
    }

    /// <summary>The root of a tree built in steps, set once its steps end.</summary>
    internal sealed class Built
    {
        /// <summary>Gets or sets the root, null until the steps end.</summary>
        public PdfDictionary? Root { get; set; }
    }

    /// <summary>One entry of a tree to build.</summary>
    internal readonly record struct Entry(long Key, PdfObject Value);

    /// <summary>Gives every entry of the tree at <paramref name="root"/> to <paramref name="visitor"/>.</summary>
    /// <param name="root">The tree's root, as the file writes it; null for none.</param>
    /// <param name="visitor">What receives the entries.</param>
    /// <typeparam name="TVisitor">The visitor's type.</typeparam>
    public static void Read<TVisitor>(PdfObject? root, ref TVisitor visitor)
        where TVisitor : struct, IVisitor
    {
        if (root is null)
        {
            return;
        }

        var visited = new HashSet<int>(SeededComparer.Instance);
        var ends = new ChainEnds();

        // The value of each key that is an object of its own, which no valid tree writes, read once by the object its chain
        // of references ends at.
        var keys = new Dictionary<PdfObjectId, long?>();
        var pending = new Stack<PdfObject>();
        pending.Push(root);

        while (pending.Count > 0)
        {
            var raw = pending.Pop();

            if (!Enters(raw, visited, ends) || raw.AsDictionary() is not { } node)
            {
                continue;
            }

            if (node.GetRaw(Nums) is var numsValue && Enters(numsValue, visited, ends) && numsValue.AsArray() is { } pairs)
            {
                for (var at = 0; at + 1 < pairs.Count; at += 2)
                {
                    if (Key(pairs[at], ends, keys) is { } key && !visitor.Visit(key, pairs[at + 1]))
                    {
                        return;
                    }
                }
            }

            if (node.GetRaw(PdfName.Kids) is var kidsValue && Enters(kidsValue, visited, ends) && kidsValue.AsArray() is { } kids)
            {
                // Pushed from the last, so that the first kid's entries come first.
                for (var at = kids.Count - 1; at >= 0; at--)
                {
                    pending.Push(kids[at]);
                }
            }
        }
    }

    /// <summary>
    /// Determines whether <paramref name="value"/> is entered: a direct value always, since its holder is entered once; a
    /// reference the first time the object its chain ends at is met, as <see cref="PdfReference.Target"/> gives it, each link
    /// read once (<see cref="ChainEnds"/>), so that a node or an array listed again, or reached through another chain, is not
    /// read again.
    /// </summary>
    private static bool Enters(PdfObject? value, HashSet<int> visited, ChainEnds ends) =>
        value is not PdfReference reference || visited.Add(ends.Of(reference).Number);

    /// <summary>Gives the integer key <paramref name="raw"/> holds: one that is an object of its own read once.</summary>
    private static long? Key(PdfObject raw, ChainEnds ends, Dictionary<PdfObjectId, long?> keys)
    {
        if (raw is not PdfReference reference)
        {
            return raw.AsInteger();
        }

        var end = ends.Of(reference);

        if (!keys.TryGetValue(end, out var key))
        {
            key = raw.AsInteger();
            keys.Add(end, key);
        }

        return key;
    }

    /// <summary>Builds a balanced tree over <paramref name="entries"/>, sorted by key.</summary>
    /// <param name="entries">The entries, sorted by key, each key once.</param>
    /// <param name="sink">What places each node but the root.</param>
    /// <returns>The root, which the caller places.</returns>
    public static PdfDictionary Build(IReadOnlyList<Entry> entries, ISink sink)
    {
        var root = new Built();

        foreach (var _ in Build(entries, sink, root))
        {
        }

        return root.Root!;
    }

    /// <summary>
    /// Builds a balanced tree over <paramref name="entries"/>, sorted by key, a step after each node <paramref name="sink"/>
    /// places, the root given to <paramref name="built"/> at the end.
    /// </summary>
    /// <param name="entries">The entries, sorted by key, each key once.</param>
    /// <param name="sink">What places each node but the root.</param>
    /// <param name="built">Given the root, which the caller places, once the steps end.</param>
    /// <returns>A step after each node placed, where a writer may be flushed.</returns>
    public static IEnumerable<bool> Build(IReadOnlyList<Entry> entries, ISink sink, Built built)
    {
        if (entries.Count <= LeafSize)
        {
            var root = new PdfDictionary(1);
            root.Set(Nums, Pairs(entries, 0, entries.Count));
            built.Root = root;
            yield break;
        }

        // The leaves, each with the first and last key it holds.
        var level = new List<(PdfReference Node, long First, long Last)>((entries.Count + LeafSize - 1) / LeafSize);

        for (var start = 0; start < entries.Count; start += LeafSize)
        {
            var count = Math.Min(LeafSize, entries.Count - start);
            var leaf = new PdfDictionary(2);
            leaf.Set(Limits, Range(entries[start].Key, entries[start + count - 1].Key));
            leaf.Set(Nums, Pairs(entries, start, count));
            level.Add((sink.Add(leaf), entries[start].Key, entries[start + count - 1].Key));
            yield return true;
        }

        while (level.Count > FanOut)
        {
            var above = new List<(PdfReference Node, long First, long Last)>((level.Count + FanOut - 1) / FanOut);

            for (var start = 0; start < level.Count; start += FanOut)
            {
                var count = Math.Min(FanOut, level.Count - start);
                var node = new PdfDictionary(2);
                node.Set(Limits, Range(level[start].First, level[start + count - 1].Last));
                node.Set(PdfName.Kids, Kids(level, start, count));
                above.Add((sink.Add(node), level[start].First, level[start + count - 1].Last));
                yield return true;
            }

            level = above;
        }

        var top = new PdfDictionary(1);
        top.Set(PdfName.Kids, Kids(level, 0, level.Count));
        built.Root = top;
    }

    private static PdfArray Pairs(IReadOnlyList<Entry> entries, int start, int count)
    {
        var pairs = new PdfArray(count * 2);

        for (var at = start; at < start + count; at++)
        {
            pairs.Add(PdfInteger.Create(entries[at].Key));
            pairs.Add(entries[at].Value);
        }

        return pairs;
    }

    private static PdfArray Range(long first, long last) => new([PdfInteger.Create(first), PdfInteger.Create(last)]);

    private static PdfArray Kids(List<(PdfReference Node, long First, long Last)> level, int start, int count)
    {
        var kids = new PdfArray(count);

        for (var at = start; at < start + count; at++)
        {
            kids.Add(level[at].Node);
        }

        return kids;
    }
}
