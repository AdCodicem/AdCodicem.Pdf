using System.Buffers;
using System.Buffers.Binary;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Builds a name tree (ISO 32000-1, 7.9.6) over pairs sorted by their keys (<see cref="Compare"/>): balanced, every node holding
/// at most <see cref="FanOut"/> pairs or kids, each node but the root with its <c>/Limits</c>. A tree of <see cref="FanOut"/>
/// pairs or fewer is its root alone.
/// </summary>
/// <remarks>
/// <para>
/// The nodes are made from the leaves up, so that each holds references to kids already made: written into a
/// <see cref="PdfWriter"/> as they are made (<see cref="Write"/>, <see cref="Writing"/>), or added to a document's change set
/// (<see cref="Build"/>). The same pairs give the same nodes, in the same order (invariant 6).
/// </para>
/// <para>
/// <b>Order.</b> The keys are sorted by the text they read as (<see cref="PdfString.ToText"/>), a scalar value after another,
/// and keys of one text by their bytes: the maintainer's choice of 2026-12-16 (#931). ISO 32000 sorts a tree's keys by their
/// bytes, its keys in one encoding; producers mix them — Acrobat writes an attachment's key in UTF-16BE even when it is
/// ASCII —, and readers then disagree: qpdf and pdfium compare the keys decoded, a tree sorted by bytes being one qpdf reports
/// unsorted and repairs and pdfium searches past what a leaf holds, while pdf.js compares bytes but reads the trees it lists
/// whole and looks a destination its search misses up in the whole tree. Sorted by text, a tree is one every reader finds a
/// key in, and the order of bytes wherever its keys are ASCII or all in UTF-16BE below the surrogates. Keys that are no text,
/// the digests of <c>/IDS</c>, are sorted by their bytes alone.
/// </para>
/// </remarks>
internal static class NameTreeWriter
{
    /// <summary>The most pairs a leaf holds, and the most kids a node holds.</summary>
    public const int FanOut = 32;

    private static readonly PdfName Limits = PdfName.Get("Limits");

    /// <summary>The bytes of a UTF-16BE unit that may not read as itself: 1B, of U+001B, and a surrogate's high byte.</summary>
    private static readonly SearchValues<byte> Unplain = SearchValues.Create([0x1B, 0xD8, 0xD9, 0xDA, 0xDB, 0xDC, 0xDD, 0xDE, 0xDF]);

    /// <summary>Writes the tree into <paramref name="writer"/>, and gives its root's number.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="sorted">The pairs, sorted by their keys (<see cref="Sort"/>), each key once; their values as the output holds them.</param>
    /// <param name="map">What maps the references the values hold; the nodes' own references pass through any copier's map.</param>
    /// <param name="objectStreams">Whether the nodes go into object streams.</param>
    /// <param name="byBytes">Whether the keys are sorted by their bytes alone (<see cref="Sort"/>).</param>
    public static PdfObjectId Write(
        IObjectOutput writer,
        IReadOnlyList<(PdfString Key, PdfObject Value)> sorted,
        IPdfReferenceMap map,
        bool objectStreams,
        bool byBytes = false)
    {
        var written = new Written();

        foreach (var _ in Writing(writer, sorted, map, objectStreams, written, byBytes))
        {
        }

        return written.Root;
    }

    /// <summary>
    /// Writes the tree into <paramref name="writer"/> as <see cref="Write"/> does, a step after each node, its root's number given to <paramref name="written"/> once the steps end.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="sorted">The pairs, sorted by their keys (<see cref="Sort"/>), each key once; their values as the output holds them.</param>
    /// <param name="map">What maps the references the values hold; the nodes' own references pass through any copier's map.</param>
    /// <param name="objectStreams">Whether the nodes go into object streams.</param>
    /// <param name="written">Given the root's number once the steps end.</param>
    /// <param name="byBytes">Whether the keys are sorted by their bytes alone (<see cref="Sort"/>).</param>
    /// <returns>A step after each node written, where the writer may be flushed.</returns>
    public static IEnumerable<bool> Writing(
        IObjectOutput writer,
        IReadOnlyList<(PdfString Key, PdfObject Value)> sorted,
        IPdfReferenceMap map,
        bool objectStreams,
        Written written,
        bool byBytes = false)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Check(sorted, byBytes);
        var root = new NumberTree.Built();

        foreach (var step in Nodes(sorted, node => Place(writer, node, map, objectStreams), root))
        {
            yield return step;
        }

        var rootId = writer.Reserve();
        writer.WriteObject(rootId, root.Root!, map, objectStreams);
        written.Root = rootId;
    }

    /// <summary>
    /// Makes the tree's nodes, each but the root given to <paramref name="add"/>, which returns the reference its parent holds,
    /// and gives the root, which the caller places.
    /// </summary>
    /// <param name="sorted">The pairs, sorted by their keys (<see cref="Sort"/>), each key once.</param>
    /// <param name="add">Makes a node an object, and gives the reference to it.</param>
    /// <param name="byBytes">Whether the keys are sorted by their bytes alone (<see cref="Sort"/>).</param>
    /// <exception cref="ArgumentException">A key is not after the one before it.</exception>
    public static PdfDictionary Build(IReadOnlyList<(PdfString Key, PdfObject Value)> sorted, Func<PdfDictionary, PdfReference> add, bool byBytes = false)
    {
        Check(sorted, byBytes);
        ArgumentNullException.ThrowIfNull(add);
        var root = new NumberTree.Built();

        foreach (var _ in Nodes(sorted, add, root))
        {
        }

        return root.Root!;
    }

    /// <summary>Refuses pairs whose keys are not sorted (<see cref="Sort"/>), each once.</summary>
    private static void Check(IReadOnlyList<(PdfString Key, PdfObject Value)> sorted, bool byBytes)
    {
        ArgumentNullException.ThrowIfNull(sorted);

        for (var i = 1; i < sorted.Count; i++)
        {
            if ((byBytes ? CompareBytes(sorted[i - 1].Key, sorted[i].Key) : Compare(sorted[i - 1].Key, sorted[i].Key)) >= 0)
            {
                throw new ArgumentException($"Pair {i}'s key is not after the key before it: a name tree's keys are sorted, each once.", nameof(sorted));
            }
        }
    }

    private static PdfReference Place(IObjectOutput writer, PdfDictionary node, IPdfReferenceMap map, bool objectStreams)
    {
        var id = writer.Reserve();
        writer.WriteObject(id, node, map, objectStreams);
        return PdfObjectCopier.Own(id);
    }

    /// <summary>Makes the nodes of a tree over sorted pairs, a step after each node <paramref name="add"/> places.</summary>
    private static IEnumerable<bool> Nodes(IReadOnlyList<(PdfString Key, PdfObject Value)> sorted, Func<PdfDictionary, PdfReference> add, NumberTree.Built built)
    {
        if (sorted.Count <= FanOut)
        {
            built.Root = Leaf(sorted, 0, sorted.Count, limits: false);
            yield break;
        }

        // The leaves, then each level above them, until one level fits in the root.
        var level = new List<(PdfReference Node, PdfString First, PdfString Last)>((sorted.Count + FanOut - 1) / FanOut);

        for (var start = 0; start < sorted.Count; start += FanOut)
        {
            var end = Math.Min(start + FanOut, sorted.Count);
            level.Add((add(Leaf(sorted, start, end, limits: true)), sorted[start].Key, sorted[end - 1].Key));
            yield return true;
        }

        while (level.Count > FanOut)
        {
            var above = new List<(PdfReference Node, PdfString First, PdfString Last)>((level.Count + FanOut - 1) / FanOut);

            for (var start = 0; start < level.Count; start += FanOut)
            {
                var end = Math.Min(start + FanOut, level.Count);
                above.Add((add(Node(level, start, end, limits: true)), level[start].First, level[end - 1].Last));
                yield return true;
            }

            level = above;
        }

        built.Root = Node(level, 0, level.Count, limits: false);
    }

    /// <summary>The number of a tree's root written in steps, set once its steps end.</summary>
    internal sealed class Written
    {
        /// <summary>Gets or sets the root's number.</summary>
        public PdfObjectId Root { get; set; }
    }

    /// <summary>
    /// Sorts <paramref name="pairs"/> by their keys, in the order a name tree holds them (<see cref="Compare"/>), or by their
    /// bytes alone where the keys are no text — the digests of <c>/IDS</c> —, as ISO 32000 sorts a tree.
    /// </summary>
    public static void Sort(List<(PdfString Key, PdfObject Value)> pairs, bool byBytes = false)
    {
        ArgumentNullException.ThrowIfNull(pairs);

        if (byBytes)
        {
            pairs.Sort(static (left, right) => CompareBytes(left.Key, right.Key));
        }
        else
        {
            pairs.Sort(static (left, right) => Compare(left.Key, right.Key));
        }
    }

    /// <summary>
    /// Compares two keys as a name tree orders them: by the text they read as, a scalar value after another — the order of
    /// their UTF-8 bytes, which qpdf compares —, a text before a longer one it starts; two keys of one text by their bytes.
    /// </summary>
    /// <remarks>
    /// Both keys are decoded as they are compared, allocating nothing. Two keys in PDFDocEncoding, as most are, read a
    /// character a byte, each byte its own character: the bytes they share read alike, and the first that differs decides,
    /// found as their bytes are compared. Two keys in UTF-16BE do the same a unit at a time, where the units they share and
    /// the first two that differ each read as themselves — none a surrogate nor the U+001B that opens a language escape
    /// (<c>NameTreeOrderBenchmarks</c>).
    /// </remarks>
    public static int Compare(PdfString left, PdfString right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        var one = left.Bytes.Span;
        var other = right.Bytes.Span;
        var form = PdfTextDecoder.FormOf(one, out _);

        if (form == PdfTextDecoder.FormOf(other, out _))
        {
            if (form == PdfTextForm.PdfDocEncoding)
            {
                var shared = one.CommonPrefixLength(other);

                return shared == one.Length || shared == other.Length
                    ? one.Length.CompareTo(other.Length)
                    : PdfDocEncoding.Decode(one[shared]).CompareTo(PdfDocEncoding.Decode(other[shared]));
            }

            if (form == PdfTextForm.Utf16BigEndian && CompareUnits(one, other) is { } order)
            {
                return order;
            }
        }

        var first = new PdfTextDecoder(one);
        var second = new PdfTextDecoder(other);

        while (first.TryRead(out var character))
        {
            if (!second.TryRead(out var against))
            {
                return 1;
            }

            if (character != against)
            {
                return character.Value.CompareTo(against.Value);
            }
        }

        return second.TryRead(out _) ? -1 : one.SequenceCompareTo(other);
    }

    /// <summary>Compares two keys by their bytes alone.</summary>
    private static int CompareBytes(PdfString left, PdfString right) => left.Bytes.Span.SequenceCompareTo(right.Bytes.Span);

    /// <summary>
    /// Compares two keys in UTF-16BE, both of whole units, by their units where each the comparison meets reads as itself,
    /// or gives null, to be decoded.
    /// </summary>
    private static int? CompareUnits(ReadOnlySpan<byte> one, ReadOnlySpan<byte> other)
    {
        if (one.Length % 2 != 0 || other.Length % 2 != 0)
        {
            return null;
        }

        // The byte order mark is shared: the units start after it, and the first that differs starts at an even offset. The
        // units shared read as themselves where no byte of theirs is 1B or a surrogate's high byte, a test one search makes;
        // where a byte is, a low byte alike among them, each unit is tested.
        var differing = one.CommonPrefixLength(other) & ~1;

        if (one[2..differing].ContainsAny(Unplain))
        {
            for (var at = 2; at < differing; at += 2)
            {
                if (!Plain(one, at))
                {
                    return null;
                }
            }
        }

        if (differing == one.Length || differing == other.Length)
        {
            // One key's units start the other's: its text starts the other's, or is the other's when what follows is an
            // escape, and its bytes come first.
            return one.Length.CompareTo(other.Length);
        }

        return Plain(one, differing) && Plain(other, differing)
            ? BinaryPrimitives.ReadUInt16BigEndian(one[differing..]).CompareTo(BinaryPrimitives.ReadUInt16BigEndian(other[differing..]))
            : null;
    }

    /// <summary>Whether the UTF-16BE unit at <paramref name="at"/> reads as itself: no surrogate and no U+001B.</summary>
    private static bool Plain(ReadOnlySpan<byte> key, int at)
    {
        var unit = (char)BinaryPrimitives.ReadUInt16BigEndian(key[at..]);
        return unit != '\u001B' && !char.IsSurrogate(unit);
    }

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
