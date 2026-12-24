using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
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
/// <para>
/// <b>Reported.</b> Every reader of a catalog's name tree reports what the walk left out the same way: a warning recorded on
/// the document, once for the document and the tree however many times it is read (<see cref="Report"/>), which an assembly
/// carries into its report under the part. The embedded files' tree is reported under its own code, by the attachments that
/// list it; every other tree under <see cref="PdfDiagnosticCode.NameTreeEntriesIgnored"/> (<see cref="Read(PdfDocument, PdfObject?, PdfName, Func{PdfObject, bool}?)"/>).
/// </para>
/// </remarks>
internal static class NameTreeReader
{
    /// <summary>
    /// Reads the pairs of the name tree the catalog's <c>/Names</c> holds under <paramref name="tree"/>, whose root is
    /// <paramref name="root"/>, reporting what the walk left out (<see cref="PdfDiagnosticCode.NameTreeEntriesIgnored"/>).
    /// </summary>
    /// <param name="document">The document the tree is read from, whose operation's monitor is checked at each node.</param>
    /// <param name="root">The tree's root, as its holder holds it: a reference, a dictionary, or null for no tree.</param>
    /// <param name="tree">The key of <c>/Names</c> that holds the tree.</param>
    /// <param name="admit">
    /// Weighs each object the walk reads, given once, and tells whether to go on: false ends the walk there, with the pairs
    /// taken so far. Null weighs nothing.
    /// </param>
    /// <returns>The pairs, in the tree's order, each key once.</returns>
    /// <exception cref="OperationCanceledException">The monitor's token was canceled.</exception>
    public static List<(PdfString Key, PdfObject Value)> Read(PdfDocument document, PdfObject? root, PdfName tree, Func<PdfObject, bool>? admit = null)
    {
        var pairs = Read(document, root, out var faults, admit);
        Report(document, tree, faults, PdfDiagnosticCode.NameTreeEntriesIgnored, $"The name tree /Names {tree}", "what they hold is not read, and a merge carries none of it.");
        return pairs;
    }

    /// <summary>
    /// Records on <paramref name="document"/> what a walk of the name tree <paramref name="tree"/> left out, the first time the
    /// document's walks of that tree leave something out: a warning under <paramref name="code"/>, with no position.
    /// </summary>
    /// <param name="document">The document the tree was read from.</param>
    /// <param name="tree">The key of <c>/Names</c> that holds the tree.</param>
    /// <param name="faults">What the walk left out.</param>
    /// <param name="code">The code the faults are reported under.</param>
    /// <param name="subject">What the message names, as its subject: the tree.</param>
    /// <param name="consequence">What the message says follows, after its colon.</param>
    public static void Report(PdfDocument document, PdfName tree, NameTreeFaults faults, PdfDiagnosticCode code, string subject, string consequence)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (faults.IsClean || !document.FirstNameTreeReport(tree))
        {
            return;
        }

        document.Diagnostics.Record(
            PdfDiagnosticSeverity.Warning,
            code,
            string.Create(
                CultureInfo.InvariantCulture,
                $"{subject} holds {faults.Keys} key(s) met again, {faults.Pairs} pair(s) whose key is no string and {faults.Nodes} node(s) met again or no dictionary: {consequence}"));
    }

    /// <summary>Reads the pairs of the name tree whose root is <paramref name="root"/>, counting what it left out.</summary>
    /// <param name="document">The document the tree is read from, whose operation's monitor is checked at each node.</param>
    /// <param name="root">The tree's root, as its holder holds it: a reference, a dictionary, or null for no tree.</param>
    /// <param name="faults">What the walk left out: nodes met again or no dictionary, pairs without a string key, keys met again.</param>
    /// <param name="admit">Weighs each object the walk reads, and tells whether to go on; null weighs nothing.</param>
    /// <returns>The pairs, in the tree's order, each key once.</returns>
    /// <exception cref="OperationCanceledException">The monitor's token was canceled.</exception>
    public static List<(PdfString Key, PdfObject Value)> Read(
        PdfDocument document, PdfObject? root, out NameTreeFaults faults, Func<PdfObject, bool>? admit = null)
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

        var weigher = new Weigher(admit);

        if (root is not null)
        {
            if (root is not PdfReference)
            {
                weigher.Weigh(root);
            }

            pending.Push((root, null));
        }

        while (pending.Count > 0 && !weigher.Ended)
        {
            document.Reader.Monitor.Check();
            var (raw, held) = pending.Pop();

            // The pairs of a node that has kids as well, taken once its kids are.
            if (held is not null)
            {
                Take(document.Reader, held, pairs, keys, keyObjects, ends, weigher, ref skipped, ref repeated);
                continue;
            }

            // A node met again — a kid that names an ancestor, one node listed twice — gives nothing more.
            if (!Enter(document, raw!, numbers, weigher, out var resolved))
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

            var names = Array(document, node.GetRaw(PdfName.Names), numbers, weigher, ref nodes);

            // The kids, pushed last first, are walked in order, before the node's own pairs, which follow them on the stack.
            if (node.GetRaw(PdfName.Kids) is { } kidsRaw)
            {
                if (Array(document, kidsRaw, numbers, weigher, ref nodes) is { } kids)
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
                Take(document.Reader, names, pairs, keys, keyObjects, ends, weigher, ref skipped, ref repeated);
            }
        }

        // A walk ended early met only some of the faults: a later one, whole, reports them.
        faults = weigher.Ended ? default : new NameTreeFaults(nodes, skipped, repeated);
        return pairs;
    }

    /// <summary>
    /// Takes the pairs of one node's <c>/Names</c> array. A key that is an object of its own is read once, whatever the number
    /// of pairs and chains of references that name it, <paramref name="keyObjects"/> keeping whether it was a string by the
    /// object the chain ends at: a pair that names it again names a key met again, or no key.
    /// </summary>
    private static void Take(
        PdfFileReader reader, PdfArray names, List<(PdfString Key, PdfObject Value)> pairs, HashSet<string> keys, Dictionary<PdfObjectId, bool> keyObjects,
        ChainEnds ends, Weigher weigher, ref int skipped, ref int repeated)
    {
        var at = 0;

        for (; at + 1 < names.Count && !weigher.Ended; at += 2)
        {
            reader.Monitor.Check();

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

            var resolved = names[at].Resolve();
            var key = resolved as PdfString;

            if (names[at] is PdfReference read)
            {
                keyObjects.Add(ends.Of(read), key is not null);
                weigher.Weigh(resolved);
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
    private static PdfArray? Array(PdfDocument document, PdfObject? raw, HashSet<PdfObjectId> numbers, Weigher weigher, ref int nodes)
    {
        if (raw is null)
        {
            return null;
        }

        if (!Enter(document, raw, numbers, weigher, out var resolved))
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
    private static bool Enter(PdfDocument document, PdfObject raw, HashSet<PdfObjectId> numbers, Weigher weigher, out PdfObject resolved)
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

        if (raw is PdfReference)
        {
            // What a node holds directly was weighed with the object that holds it.
            weigher.Weigh(resolved);
        }

        return true;
    }

    /// <summary>Gives each object a walk reads to the caller's weighing, if there is one, until it ends the walk.</summary>
    private sealed class Weigher(Func<PdfObject, bool>? admit = null)
    {
        /// <summary>Gets a value indicating whether the caller's weighing ended the walk.</summary>
        public bool Ended { get; private set; }

        public void Weigh(PdfObject value) => Ended |= admit is not null && !admit(value);
    }
}
