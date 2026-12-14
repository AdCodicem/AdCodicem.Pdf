using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Builds a name tree (ISO 32000-1, 7.9.6) over pairs sorted by their keys' bytes: balanced, every node holding at most
/// <see cref="FanOut"/> pairs or kids, each node but the root with its <c>/Limits</c>. A tree of <see cref="FanOut"/> pairs or
/// fewer is its root alone.
/// </summary>
/// <remarks>
/// The nodes are made from the leaves up, so that each holds references to kids already made: written into a
/// <see cref="PdfWriter"/> as they are made (<see cref="Write"/>), or added to a document's change set
/// (<see cref="Build"/>). The same pairs give the same nodes, in the same order (invariant 6).
/// </remarks>
internal static class NameTreeWriter
{
    /// <summary>The most pairs a leaf holds, and the most kids a node holds.</summary>
    public const int FanOut = 32;

    private static readonly PdfName Limits = PdfName.Get("Limits");

    /// <summary>Writes the tree into <paramref name="writer"/>, and gives its root's number.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="sorted">The pairs, sorted by their keys' bytes, each key once; their values as the output holds them.</param>
    /// <param name="map">What maps the references the values hold; the nodes' own references pass through any copier's map.</param>
    /// <param name="objectStreams">Whether the nodes go into object streams.</param>
    public static PdfObjectId Write(PdfWriter writer, IReadOnlyList<(PdfString Key, PdfObject Value)> sorted, IPdfReferenceMap map, bool objectStreams)
    {
        ArgumentNullException.ThrowIfNull(writer);
        var root = Build(sorted, node =>
        {
            var id = writer.Reserve();
            writer.WriteObject(id, node, map, objectStreams);
            return PdfObjectCopier.Own(id);
        });
        var rootId = writer.Reserve();
        writer.WriteObject(rootId, root, map, objectStreams);
        return rootId;
    }

    /// <summary>
    /// Makes the tree's nodes, each but the root given to <paramref name="add"/>, which returns the reference its parent holds,
    /// and gives the root, which the caller places.
    /// </summary>
    /// <param name="sorted">The pairs, sorted by their keys' bytes, each key once.</param>
    /// <param name="add">Makes a node an object, and gives the reference to it.</param>
    /// <exception cref="ArgumentException">A key is not after the one before it.</exception>
    public static PdfDictionary Build(IReadOnlyList<(PdfString Key, PdfObject Value)> sorted, Func<PdfDictionary, PdfReference> add)
    {
        ArgumentNullException.ThrowIfNull(sorted);
        ArgumentNullException.ThrowIfNull(add);

        for (var i = 1; i < sorted.Count; i++)
        {
            if (Compare(sorted[i - 1].Key, sorted[i].Key) >= 0)
            {
                throw new ArgumentException($"Pair {i}'s key is not after the key before it: a name tree's keys are sorted by their bytes, each once.", nameof(sorted));
            }
        }

        if (sorted.Count <= FanOut)
        {
            return Leaf(sorted, 0, sorted.Count, limits: false);
        }

        // The leaves, then each level above them, until one level fits in the root.
        var level = new List<(PdfReference Node, PdfString First, PdfString Last)>((sorted.Count + FanOut - 1) / FanOut);

        for (var start = 0; start < sorted.Count; start += FanOut)
        {
            var end = Math.Min(start + FanOut, sorted.Count);
            level.Add((add(Leaf(sorted, start, end, limits: true)), sorted[start].Key, sorted[end - 1].Key));
        }

        while (level.Count > FanOut)
        {
            var above = new List<(PdfReference Node, PdfString First, PdfString Last)>((level.Count + FanOut - 1) / FanOut);

            for (var start = 0; start < level.Count; start += FanOut)
            {
                var end = Math.Min(start + FanOut, level.Count);
                above.Add((add(Node(level, start, end, limits: true)), level[start].First, level[end - 1].Last));
            }

            level = above;
        }

        return Node(level, 0, level.Count, limits: false);
    }

    /// <summary>Compares two keys by their bytes, as a name tree orders them.</summary>
    public static int Compare(PdfString left, PdfString right) => left.Bytes.Span.SequenceCompareTo(right.Bytes.Span);

    private static PdfDictionary Leaf(IReadOnlyList<(PdfString Key, PdfObject Value)> sorted, int start, int end, bool limits)
    {
        var names = new PdfArray(2 * (end - start));

        for (var i = start; i < end; i++)
        {
            names.Add(sorted[i].Key);
            names.Add(sorted[i].Value);
        }

        var leaf = new PdfDictionary(2);
        leaf.Set(PdfName.Names, names);

        if (limits)
        {
            leaf.Set(Limits, new PdfArray([sorted[start].Key, sorted[end - 1].Key]));
        }

        return leaf;
    }

    private static PdfDictionary Node(List<(PdfReference Node, PdfString First, PdfString Last)> level, int start, int end, bool limits)
    {
        var kids = new PdfArray(end - start);

        for (var i = start; i < end; i++)
        {
            kids.Add(level[i].Node);
        }

        var node = new PdfDictionary(2);
        node.Set(PdfName.Kids, kids);

        if (limits)
        {
            node.Set(Limits, new PdfArray([level[start].First, level[end - 1].Last]));
        }

        return node;
    }
}
