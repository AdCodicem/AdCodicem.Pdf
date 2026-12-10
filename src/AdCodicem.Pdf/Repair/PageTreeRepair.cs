using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Repair;

/// <summary>
/// The page tree's remedies (ADR 62): the tree derived again from the pages it reaches — each node's <c>/Kids</c> holding
/// only the nodes and pages it can, once each, its <c>/Count</c> their pages, each kid's <c>/Parent</c> the node that lists
/// it —, and the pages nothing reaches attached at the root's end, in the order of the file.
/// </summary>
/// <remarks>
/// The tree keeps its shape: a node is changed only where it is wrong, so that a repair rewrites no more of it than the
/// damage asks. A page attached again keeps the attributes it inherited through its own <c>/Parent</c> chain — resources,
/// media box, crop box, rotation —, written into it, since the root it moves under may give others. The walk keeps a set of
/// the objects it met: each is visited once, a cycle or a node listed twice cut where it closes, and its stack holds at most
/// one frame a node of the tree. Each loop over the objects — the index put in file order, the pages gathered, the nodes
/// walked, the orphans looked for — checks the repair's token once an object (ADR 61): what it recorded is in the edits,
/// committed to the change set only at the end, and the change set is taken back on a cancellation as on any failure.
/// </remarks>
internal static class PageTreeRepair
{
    private static readonly PdfName[] Inherited = [PdfName.Resources, PdfName.MediaBox, PdfName.CropBox, PdfName.Rotate];

    /// <summary>The entries ISO 32000-1 gives a stream's dictionary (Table 5), dropped when a page written as a stream with no data becomes the dictionary it is.</summary>
    private static readonly PdfName[] StreamKeys =
        [PdfName.Length, PdfName.Filter, PdfName.DecodeParms, PdfName.Get("F"), PdfName.Get("FFilter"), PdfName.Get("FDecodeParms"), PdfName.Get("DL")];

    /// <summary>
    /// Records in the change set what the page tree <paramref name="remedies"/> ask for; returns whether it recorded any. A
    /// page is attached again only when one of the remedies names it, and only beside a tree derived again, as the plan
    /// guarantees. Where the catalog's <c>/Pages</c> names nothing the file holds — the file lost its root —, a new root
    /// gathers the pages the file holds, in its order, and the catalog's other dangling references are nulled.
    /// </summary>
    /// <exception cref="OperationCanceledException">The repair's token was canceled.</exception>
    public static bool Apply(PdfDocument document, IReadOnlyList<PdfRepairRemedy> remedies, ref int nulled, ref OperationMonitor monitor)
    {
        var rederive = false;
        HashSet<int>? orphans = null;

        foreach (var remedy in remedies)
        {
            if (remedy.Kind == PdfRepairRemedyKind.RederivePageTree)
            {
                rederive = true;
            }
            else if (remedy.Kind == PdfRepairRemedyKind.ReattachPage && remedy.Object is { } orphan)
            {
                (orphans ??= new HashSet<int>(SeededComparer.Instance)).Add(orphan.Number);
            }
        }

        if (!rederive || document.Trailer.GetRaw(PdfName.Root) is not PdfReference catalogReference ||
            document.GetObject(catalogReference.Id) is not PdfDictionary catalog)
        {
            return false;
        }

        var edits = new Edits(document);

        if (catalog.GetRaw(PdfName.Pages) is PdfReference lost && ReferenceNulling.Dangles(document, lost))
        {
            Gather(document, catalogReference, catalog, edits, ref nulled, ref monitor);
            return edits.Commit();
        }

        if (catalog.GetRaw(PdfName.Pages) is not PdfReference rootReference || document.GetObject(rootReference.Id) is not PdfDictionary root)
        {
            return false;
        }

        var visited = new HashSet<int>(SeededComparer.Instance) { rootReference.Id.Number };
        var pages = Walk(document, rootReference, root, visited, edits, ref monitor);

        if (orphans is not null)
        {
            Reattach(document, rootReference, pages, visited, orphans, edits, ref monitor);
        }

        return edits.Commit();
    }

    /// <summary>
    /// Gives the catalog a new root, which lists every page the file holds, in the order the file holds them: the root the
    /// catalog named is lost, so no page has a parent that holds — the pages are the tree's whole content. The catalog's
    /// other references to nothing are nulled, as its own remedy would have.
    /// </summary>
    /// <remarks>Reads each object of the index once, in file order, as the structural profile's orphan rule does.</remarks>
    private static void Gather(
        PdfDocument document, PdfReference catalogReference, PdfDictionary catalog, Edits edits, ref int nulled, ref OperationMonitor monitor)
    {
        var root = new PdfDictionary();
        var rootReference = document.AddObject(root);
        var kids = new PdfArray();
        var inheritance = new Inheritance(document);

        foreach (var (number, generation) in InFileOrder(document, ref monitor))
        {
            monitor.Check();
            var id = new PdfObjectId(number, generation);

            if (document.GetObject(id) is not PdfDictionary page || page.GetName(PdfName.Type) != PdfName.Page)
            {
                continue;
            }

            var copy = edits.Writable(id, page);

            inheritance.Give(page, copy, ref monitor);

            copy.Set(PdfName.Parent, rootReference);
            kids.Add(new PdfReference(id, document.ObjectSource));
        }

        root.Set(PdfName.Type, PdfName.Pages);
        root.Set(PdfName.Kids, kids);
        root.Set(PdfName.Count, PdfInteger.Create(kids.Count));
        var mended = (PdfDictionary)ReferenceNulling.Null(document, catalog, ref nulled);
        mended = edits.Writable(catalogReference.Id, mended);
        mended.Set(PdfName.Pages, rootReference);
    }

    /// <summary>Walks the tree from its root, mending each node on the way out; returns the root's count of pages.</summary>
    private static long Walk(
        PdfDocument document, PdfReference rootReference, PdfDictionary root, HashSet<int> visited, Edits edits, ref OperationMonitor monitor)
    {
        var stack = new Stack<Frame>();
        stack.Push(new Frame(rootReference, root));
        long total = 0;

        while (stack.TryPeek(out var frame))
        {
            monitor.Check();

            if (frame.Next < frame.Kids.Count)
            {
                var item = frame.Kids[frame.Next++];

                if (item is not PdfReference reference || visited.Contains(reference.Id.Number) ||
                    KidOf(document, reference, edits) is not { } kid)
                {
                    // Not a reference, met before — a cycle, or a node listed twice —, or naming no dictionary: left out. A
                    // reference that names nothing, under another generation, leaves its number free for an orphan to claim.
                    frame.Changed = true;
                    continue;
                }

                _ = visited.Add(reference.Id.Number);

                if (kid.GetRaw(PdfName.Parent) is not PdfReference parent || parent.Id != frame.Reference.Id)
                {
                    edits.Writable(reference.Id, kid).Set(PdfName.Parent, frame.Reference);
                }

                frame.NewKids.Add(reference);

                if (IsNode(kid))
                {
                    stack.Push(new Frame(reference, kid));
                }
                else
                {
                    frame.Count++;
                }

                continue;
            }

            _ = stack.Pop();

            if (frame.Changed || frame.Node.GetInteger(PdfName.Count) != frame.Count || frame.Node.GetRaw(PdfName.Kids) is not PdfArray)
            {
                var node = edits.Writable(frame.Reference.Id, frame.Node);
                node.Set(PdfName.Kids, ToArray(frame.NewKids));
                node.Set(PdfName.Count, PdfInteger.Create(frame.Count));
            }

            if (stack.TryPeek(out var parentFrame))
            {
                parentFrame.Count += frame.Count;
            }
            else
            {
                total = frame.Count;
            }
        }

        return total;
    }

    /// <summary>
    /// The dictionary a kid names; for a page or a node written as a stream with no data — a dictionary the producer gave
    /// <c>stream</c> and <c>endstream</c> —, its dictionary, written from now on as the dictionary it is, which loses nothing;
    /// null for anything else.
    /// </summary>
    private static PdfDictionary? KidOf(PdfDocument document, PdfReference reference, Edits edits)
    {
        switch (document.GetObject(reference.Id))
        {
            case PdfDictionary kid:
                return kid;

            case PdfStream { Data.Length: 0 } stream when stream.Dictionary.GetName(PdfName.Type) is { } type && (type == PdfName.Page || type == PdfName.Pages):
                var dictionary = edits.Writable(reference.Id, stream.Dictionary);

                foreach (var key in StreamKeys)
                {
                    _ = dictionary.Remove(key);
                }

                return dictionary;

            default:
                return null;
        }
    }

    /// <summary>
    /// Attaches at the root's end the pages nothing in the tree reaches that <paramref name="named"/> holds — those the plan's
    /// remedies name —, in the order the file holds them.
    /// </summary>
    private static void Reattach(
        PdfDocument document, PdfReference rootReference, long pages, HashSet<int> visited, HashSet<int> named, Edits edits, ref OperationMonitor monitor)
    {
        var orphans = new List<(PdfObjectId Id, PdfDictionary Page)>();

        foreach (var (number, generation) in InFileOrder(document, ref monitor))
        {
            monitor.Check();

            if (!named.Contains(number) || visited.Contains(number))
            {
                continue;
            }

            var id = new PdfObjectId(number, generation);

            if (document.GetObject(id) is PdfDictionary page && page.GetName(PdfName.Type) == PdfName.Page)
            {
                orphans.Add((id, page));
            }
        }

        if (orphans.Count == 0)
        {
            return;
        }

        var root = edits.Writable(rootReference.Id, (PdfDictionary)document.GetObject(rootReference.Id));
        var kids = root.GetRaw(PdfName.Kids) as PdfArray is { IsReadOnly: false } writable ? writable : CopyOf(root.GetRaw(PdfName.Kids) as PdfArray);
        var inheritance = new Inheritance(document);

        foreach (var (id, page) in orphans)
        {
            monitor.Check();
            var copy = edits.Writable(id, page);

            // What the page inherited through its own parents, which the root it moves under may not give.
            inheritance.Give(page, copy, ref monitor);

            copy.Set(PdfName.Parent, rootReference);
            kids.Add(new PdfReference(id, document.ObjectSource));
        }

        root.Set(PdfName.Kids, kids);
        root.Set(PdfName.Count, PdfInteger.Create(pages + orphans.Count));
    }

    /// <summary>The objects of the index in the order the file holds them: by offset, an object stream's members where the stream lies.</summary>
    private static List<(int Number, int Generation)> InFileOrder(PdfDocument document, ref OperationMonitor monitor)
    {
        var index = document.Reader.Index;
        var placed = new List<(long Offset, int Within, int Number, int Generation)>();

        foreach (var number in index.CopyNumbers())
        {
            monitor.Check();

            if (!index.TryGet(number, out var entry))
            {
                continue;
            }

            if (entry.Kind == XRefEntryKind.Regular)
            {
                placed.Add((entry.Offset, -1, number, entry.Generation));
            }
            else if (entry.Kind == XRefEntryKind.Compressed && index.TryGet(entry.ObjectStreamNumber, out var stream) &&
                stream.Kind == XRefEntryKind.Regular)
            {
                placed.Add((stream.Offset, entry.IndexInObjectStream, number, 0));
            }
        }

        placed.Sort();
        var ordered = new List<(int Number, int Generation)>(placed.Count);

        foreach (var (_, _, number, generation) in placed)
        {
            ordered.Add((number, generation));
        }

        return ordered;
    }

    /// <summary>Whether a kid is an intermediate node: typed <c>/Pages</c>, or untyped with <c>/Kids</c>.</summary>
    private static bool IsNode(PdfDictionary kid)
    {
        var type = kid.GetName(PdfName.Type);
        return type == PdfName.Pages || (type is null && kid.GetRaw(PdfName.Kids) is PdfArray);
    }

    private static PdfArray ToArray(List<PdfObject> items)
    {
        var array = new PdfArray();

        foreach (var item in items)
        {
            array.Add(item);
        }

        return array;
    }

    private static PdfArray CopyOf(PdfArray? kids) => kids?.Clone() ?? new PdfArray();

    /// <summary>
    /// What each node of the tree as read gives its pages through inheritance — resources, media box, crop box, rotation —,
    /// each node resolved once: a page takes a key from the first of its parents, followed through <c>/Parent</c>, that gives
    /// it. Many pages under one long chain walk it once, so that the work follows the nodes, not pages times depth; a chain
    /// that loops ends where it closes.
    /// </summary>
    private sealed class Inheritance(PdfDocument document)
    {
        private static readonly PdfObject?[] Nothing = new PdfObject?[Inherited.Length];

        private readonly Dictionary<int, PdfObject?[]> _given = new(SeededComparer.Instance);

        /// <summary>Writes into <paramref name="copy"/> each inherited key <paramref name="page"/> lacks and its parents give.</summary>
        public void Give(PdfDictionary page, PdfDictionary copy, ref OperationMonitor monitor)
        {
            if (page.GetRaw(PdfName.Parent) is not PdfReference parent)
            {
                return;
            }

            var given = Of(parent.Id, ref monitor);

            for (var index = 0; index < Inherited.Length; index++)
            {
                if (!page.ContainsKey(Inherited[index]) && given[index] is { } value)
                {
                    copy.Set(Inherited[index], value);
                }
            }
        }

        /// <summary>
        /// What the node <paramref name="start"/> gives, its own values or its parents', the token checked once an object read
        /// up the chain.
        /// </summary>
        private PdfObject?[] Of(PdfObjectId start, ref OperationMonitor monitor)
        {
            var path = new List<(int Number, PdfDictionary Node)>();
            var onPath = new HashSet<int>(SeededComparer.Instance);
            var above = Nothing;
            var id = start;
            var looped = false;

            // Up to a node already resolved, the top, or where the chain loops or names no dictionary.
            while (true)
            {
                if (_given.TryGetValue(id.Number, out var known))
                {
                    above = known;
                    break;
                }

                if (!onPath.Add(id.Number))
                {
                    looped = true;
                    break;
                }

                monitor.Check();

                if (document.GetObject(id) is not PdfDictionary node)
                {
                    break;
                }

                path.Add((id.Number, node));

                if (node.GetRaw(PdfName.Parent) is not PdfReference parent)
                {
                    break;
                }

                id = parent.Id;
            }

            // Down again, each node resolved from its own values and what is above it. A chain that loops, which ISO 32000
            // forbids, gives each node what lies above it from where it was entered: that answer is not kept for another entry.
            for (var index = path.Count - 1; index >= 0; index--)
            {
                var (number, node) = path[index];
                var given = new PdfObject?[Inherited.Length];

                for (var key = 0; key < Inherited.Length; key++)
                {
                    given[key] = node.GetRaw(Inherited[key]) ?? above[key];
                }

                if (!looped)
                {
                    _given[number] = given;
                }

                above = given;
            }

            return above;
        }
    }

    /// <summary>A node being walked: its kids as read, those it keeps, and the pages counted under them.</summary>
    private sealed class Frame(PdfReference reference, PdfDictionary node)
    {
        public PdfReference Reference { get; } = reference;

        public PdfDictionary Node { get; } = node;

        public PdfArray Kids { get; } = node.GetRaw(PdfName.Kids) as PdfArray ?? new PdfArray();

        public List<PdfObject> NewKids { get; } = [];

        public int Next { get; set; }

        public long Count { get; set; }

        public bool Changed { get; set; }
    }

    /// <summary>The writable copies the remedies change, one an object, recorded in the change set at the end.</summary>
    private sealed class Edits(PdfDocument document)
    {
        private readonly Dictionary<int, (PdfObjectId Id, PdfDictionary Value)> _copies = new(SeededComparer.Instance);

        public PdfDictionary Writable(PdfObjectId id, PdfDictionary value)
        {
            if (_copies.TryGetValue(id.Number, out var copy))
            {
                return copy.Value;
            }

            var writable = value.IsReadOnly ? value.Clone() : value;
            _copies.Add(id.Number, (id, writable));
            return writable;
        }

        public bool Commit()
        {
            foreach (var (_, (id, value)) in _copies)
            {
                document.SetObject(id, value);
            }

            return _copies.Count > 0;
        }
    }
}
