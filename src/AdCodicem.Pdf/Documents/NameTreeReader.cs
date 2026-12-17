using System.Text;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Reads a name tree (ISO 32000-1, 7.9.6) into its pairs, in the order the tree gives them: the embedded files, the named
/// destinations and the other trees of the catalog's <c>/Names</c>, which a merge carries and the attachments list.
/// </summary>
/// <remarks>
/// <para>
/// The walk is iterative, from an explicit stack, and enters each indirect object once, by its number: a node, an array of
/// kids or of names that is an object of its own, each link of a chain of references. So a tree whose kids name an ancestor,
/// one node or one array twice, ends, and its work follows the objects the file holds, never the times they are named. A
/// direct node — a root written in its holder, a kid a producer wrote directly where ISO 32000 asks for an indirect object —
/// is reached only through the one object that holds it, entered once; an object's identity is not used, since the reader's
/// cache may let it go and read it again. A direct node nests no deeper than the parser let it
/// (<see cref="PdfReaderLimits.MaxNestingDepth"/>). Each node's <c>/Kids</c> are walked before its <c>/Names</c>, in order;
/// ISO 32000 gives a node one or the other, and a node that has both gives what each holds. <c>/Limits</c> is not read: a
/// reader that trusts it skips what a wrong one hides.
/// </para>
/// <para>
/// A pair whose key is not a string is left out, and so is the last key of an array of odd length; a key met again keeps the
/// value it was first met with, as a search through the tree finds that one first. Each is counted in the
/// <see cref="NameTreeFaults"/> the walk gives back. The values are given as the tree holds them, references unresolved. What
/// the walk keeps is one entry per pair, the pairs the file holds, and a number or an identity per node.
/// </para>
/// </remarks>
internal static class NameTreeReader
{
    /// <summary>Reads the pairs of the name tree whose root is <paramref name="root"/>.</summary>
    /// <param name="document">The document the tree is read from, whose operation's monitor is checked at each node.</param>
    /// <param name="root">The tree's root, as its holder holds it: a reference, a dictionary, or null for no tree.</param>
    /// <returns>The pairs, in the tree's order, each key once.</returns>
    /// <exception cref="OperationCanceledException">The monitor's token was canceled.</exception>
    public static List<(PdfString Key, PdfObject Value)> Read(PdfDocument document, PdfObject? root) => Read(document, root, out _);

    /// <summary>Reads the pairs of the name tree whose root is <paramref name="root"/>, counting what it left out.</summary>
    /// <param name="document">The document the tree is read from, whose operation's monitor is checked at each node.</param>
    /// <param name="root">The tree's root, as its holder holds it: a reference, a dictionary, or null for no tree.</param>
    /// <param name="faults">What the walk left out: nodes met again or no dictionary, pairs without a string key, keys met again.</param>
    /// <returns>The pairs, in the tree's order, each key once.</returns>
    /// <exception cref="OperationCanceledException">The monitor's token was canceled.</exception>
    public static List<(PdfString Key, PdfObject Value)> Read(PdfDocument document, PdfObject? root, out NameTreeFaults faults)
    {
        ArgumentNullException.ThrowIfNull(document);
        var pairs = new List<(PdfString Key, PdfObject Value)>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var keyObjects = new Dictionary<PdfObjectId, bool>();
        var ends = new ChainEnds();
        var numbers = new HashSet<PdfObjectId>();
        var pending = new Stack<(PdfObject? Node, PdfArray? Names)>();
        var nodes = 0;
        var skipped = 0;
        var repeated = 0;

        if (root is not null)
        {
            pending.Push((root, null));
        }

        while (pending.Count > 0)
        {
            document.Reader.Monitor.Check();
            var (raw, held) = pending.Pop();

            // The pairs of a node that has kids as well, taken once its kids are.
            if (held is not null)
            {
                Take(held, pairs, keys, keyObjects, ends, ref skipped, ref repeated);
                continue;
            }

            // A node met again — a kid that names an ancestor, one node listed twice — gives nothing more.
            if (!Enter(document, raw!, numbers, out var resolved))
            {
                nodes++;
                continue;
            }

            if (resolved is not PdfDictionary node)
            {
                // A missing node, which resolves to null, holds no pair; any other value is no node.
                nodes += resolved is PdfNull ? 0 : 1;
                continue;
            }

            var names = Array(document, node.GetRaw(PdfName.Names), numbers, ref nodes);

            // The kids, pushed last first, are walked in order, before the node's own pairs, which follow them on the stack.
            if (node.GetRaw(PdfName.Kids) is { } kidsRaw)
            {
                if (Array(document, kidsRaw, numbers, ref nodes) is { } kids)
                {
                    if (names is { Count: > 0 })
                    {
                        pending.Push((null, names));
                    }

                    for (var at = kids.Count - 1; at >= 0; at--)
                    {
                        pending.Push((kids[at], null));
                    }

                    continue;
                }
            }

            if (names is not null)
            {
                Take(names, pairs, keys, keyObjects, ends, ref skipped, ref repeated);
            }
        }

        faults = new NameTreeFaults(nodes, skipped, repeated);
        return pairs;
    }

    /// <summary>
    /// Takes the pairs of one node's <c>/Names</c> array. A key that is an object of its own is read once, whatever the number
    /// of pairs and chains of references that name it, <paramref name="keyObjects"/> keeping whether it was a string by the
    /// object the chain ends at: a pair that names it again names a key met again, or no key.
    /// </summary>
    private static void Take(
        PdfArray names, List<(PdfString Key, PdfObject Value)> pairs, HashSet<string> keys, Dictionary<PdfObjectId, bool> keyObjects,
        ChainEnds ends, ref int skipped, ref int repeated)
    {
        var at = 0;

        for (; at + 1 < names.Count; at += 2)
        {
            if (names[at] is PdfReference named && keyObjects.TryGetValue(ends.Of(named), out var wasString))
            {
                if (wasString)
                {
                    repeated++;
                }
                else
                {
                    skipped++;
                }

                continue;
            }

            var key = names[at].Resolve() as PdfString;

            if (names[at] is PdfReference read)
            {
                keyObjects.Add(ends.Of(read), key is not null);
            }

            if (key is null)
            {
                skipped++;
                continue;
            }

            // Latin-1 gives each byte its own character: two keys are one string when their bytes are equal.
            if (!keys.Add(Encoding.Latin1.GetString(key.Bytes.Span)))
            {
                repeated++;
                continue;
            }

            pairs.Add((key, names[at + 1]));
        }

        skipped += names.Count - at;
    }

    /// <summary>
    /// The array <paramref name="raw"/> gives — written there, or an object of its own entered once —, null where it gives
    /// none; one met again is counted among the nodes, and gives nothing.
    /// </summary>
    private static PdfArray? Array(PdfDocument document, PdfObject? raw, HashSet<PdfObjectId> numbers, ref int nodes)
    {
        if (raw is null)
        {
            return null;
        }

        if (!Enter(document, raw, numbers, out var resolved))
        {
            nodes++;
            return null;
        }

        return resolved as PdfArray;
    }

    /// <summary>
    /// Follows <paramref name="raw"/> to the value it names, each object of the chain entered once and no more than
    /// <see cref="PdfReference.MaxChainLength"/> of them: false where one was entered already, null past the last, the chain
    /// cut reported (<see cref="Diagnostics.PdfDiagnosticCode.ObjectReferenceChainCut"/>).
    /// </summary>
    private static bool Enter(PdfDocument document, PdfObject raw, HashSet<PdfObjectId> numbers, out PdfObject resolved)
    {
        resolved = raw;

        for (var link = 0; link < PdfReference.MaxChainLength && resolved is PdfReference reference; link++)
        {
            if (!numbers.Add(reference.Id))
            {
                return false;
            }

            resolved = document.GetObject(reference.Id);
        }

        if (resolved is PdfReference)
        {
            resolved = raw.Resolve();
        }

        return true;
    }

}
