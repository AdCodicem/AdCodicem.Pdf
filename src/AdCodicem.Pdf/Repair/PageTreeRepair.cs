using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Repair;

/// <summary>
/// The page tree's remedies (ADR 62): the tree derived again from the pages it reaches — each node's <c>/Kids</c> holding
/// only the nodes and pages it can, once each, its <c>/Count</c> their pages, each kid's <c>/Parent</c> the node that lists
/// it, the root's none —, and the pages nothing reaches attached at the root's end, in the order of the file.
/// </summary>
/// <remarks>
/// The tree keeps its shape: a node is changed only where it is wrong, so that a repair rewrites no more of it than the
/// damage asks. A page attached again keeps the attributes it inherited through its own <c>/Parent</c> chain — resources,
/// media box, crop box, rotation —, written into it, or named where it weighs (<see cref="Inheritance"/>), since the root it
/// moves under may give others; it is written without the references to nothing its content array held, and reported lost
/// where it draws with one (<see cref="Attachment"/>). A root that names a parent loses it, and is given what that parent's
/// chain gave its pages in the same way. The pages attached, and those a
/// lost root gathers, are held as <see cref="PageReattachment"/> says. The walk keeps a set of
/// the objects it met: each is visited once, a cycle or a node listed twice cut where it closes, and its stack holds at most
/// one frame a node of the tree. Each loop over the objects — the index put in file order, the pages gathered, the nodes
/// walked, the orphans looked for — checks the repair's token once an object (ADR 61): what it recorded is in the edits,
/// committed to the change set only at the end, and the change set is taken back on a cancellation as on any failure.
/// What readers would have shown and the tree derived again does not — a kid that names no page, a page or a node listed
/// again — is reported as a lost page (<see cref="PdfRepairLossKind.Page"/>), at the pages the damaged tree gives it, one loss a node and a reason (#822); a page or a node
/// written in its node's array is made an object of its own, and one written as a stream the dictionary it is, the data it
/// gives up reported.
/// </remarks>
internal static class PageTreeRepair
{
    /// <summary>The count of <see cref="Inherited"/>.</summary>
    private const int InheritedCount = 4;

    private static readonly PdfName[] Inherited = [PdfName.Resources, PdfName.MediaBox, PdfName.CropBox, PdfName.Rotate];

    /// <summary>The entries ISO 32000-1 gives a stream's dictionary (Table 5), dropped when a page or a node written as a stream becomes the dictionary it is.</summary>
    private static readonly PdfName[] StreamKeys =
        [PdfName.Length, PdfName.Filter, PdfName.DecodeParms, PdfName.Get("F"), PdfName.Get("FFilter"), PdfName.Get("FDecodeParms"), PdfName.Get("DL")];

    /// <summary>
    /// Records in the change set what the page tree <paramref name="remedies"/> ask for; returns whether it recorded any. A
    /// page is attached again only beside a tree derived again, as the plan guarantees, and only when one of the remedies
    /// names it — or, where <paramref name="everyOrphan"/> says the validation counted orphans past its cap of findings, when
    /// it is a page nothing reaches whose remedy the caller did not take out (<paramref name="removed"/>): the tree repair
    /// finds them itself, as the orphan rule does (#820). Where the catalog's <c>/Pages</c> names nothing the file holds — the
    /// file lost its root —, a new root gathers the pages the file holds, in its order, and the catalog's other dangling
    /// references are nulled. What the tree derived again leaves out, or a kid gives up, goes into <paramref name="losses"/>.
    /// </summary>
    /// <exception cref="OperationCanceledException">The repair's token was canceled.</exception>
    public static bool Apply(
        PdfDocument document,
        IReadOnlyList<PdfRepairRemedy> remedies,
        HashSet<int> removed,
        bool everyOrphan,
        List<PdfRepairLoss> losses,
        ref int nulled,
        ref OperationMonitor monitor)
    {
        var rederive = false;
        HashSet<int>? orphans = null;

        foreach (var remedy in remedies)
        {
            rederive |= remedy.Kind == PdfRepairRemedyKind.RederivePageTree;

            // A remedy an orphan's finding justifies attaches its page: its own, or the tree derived again where the index lost
            // part of it (#865).
            if (remedy.Finding.RuleId == PdfValidationRuleIds.PageTreePageOrphaned && remedy.Object is { } orphan)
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
            var gathered = Gather(document, catalogReference, catalog, edits, losses, ref nulled, ref monitor);
            return Commit(document, edits, gathered);
        }

        if (catalog.GetRaw(PdfName.Pages) is not PdfReference rootReference || document.GetObject(rootReference.Id) is not PdfDictionary root)
        {
            return false;
        }

        var visited = new HashSet<int>(SeededComparer.Instance) { rootReference.Id.Number };
        var pages = Walk(document, rootReference, root, visited, edits, losses, ref monitor);

        if (root.GetRaw(PdfName.Parent) is not null)
        {
            // The root names a parent, which only the nodes below it may (ISO 32000-1, 7.7.3.2): the parent goes, and with it
            // what its chain gave the root's pages through inheritance, which the root is given instead (#823).
            var mended = edits.Writable(rootReference.Id, root);
            new Inheritance(document, share: false).Give(root, mended, ref monitor);
            _ = mended.Remove(PdfName.Parent);
        }

        var reattachment = orphans is not null || everyOrphan
            ? Reattach(document, rootReference, pages, visited, orphans, everyOrphan, removed, edits, losses, ref nulled, ref monitor)
            : null;

        return Commit(document, edits, reattachment);
    }

    /// <summary>
    /// Records the edits in the change set, then the pages <paramref name="reattachment"/> attaches, whose root is among them;
    /// returns whether it recorded any.
    /// </summary>
    private static bool Commit(PdfDocument document, Edits edits, PageReattachment? reattachment)
    {
        var committed = edits.Commit();

        if (reattachment is null)
        {
            return committed;
        }

        document.ReattachPages(reattachment);
        return true;
    }

    /// <summary>
    /// Gives the catalog a new root, which lists every page the file holds, in the order the file holds them: the root the
    /// catalog named is lost, so no page has a parent that holds — the pages are the tree's whole content. The catalog's
    /// other references to nothing are nulled, as its own remedy would have.
    /// </summary>
    /// <remarks>
    /// Reads each object of the index once, in file order, as the structural profile's orphan rule does. The pages are
    /// attached as <see cref="Reattach"/> attaches them (<see cref="Attachment"/>).
    /// </remarks>
    private static PageReattachment Gather(
        PdfDocument document, PdfReference catalogReference, PdfDictionary catalog, Edits edits, List<PdfRepairLoss> losses, ref int nulled,
        ref OperationMonitor monitor)
    {
        var root = new PdfDictionary();
        var rootReference = document.AddObject(root);
        var kids = new PdfArray();
        var attachment = new Attachment(document, rootReference);

        foreach (var (number, generation) in InFileOrder(document, ref monitor))
        {
            monitor.Check();
            var id = new PdfObjectId(number, generation);

            if (document.GetObject(id) is not PdfDictionary page || page.GetName(PdfName.Type) != PdfName.Page)
            {
                continue;
            }

            if (attachment.Add(id, page, edits, ref nulled, ref monitor))
            {
                losses.Add(LossAccounting.PageLoss(attachment.Count - 1));
            }
        }

        root.Set(PdfName.Type, PdfName.Pages);
        root.Set(PdfName.Kids, kids);
        root.Set(PdfName.Count, PdfInteger.Create(attachment.Count));
        var mended = (PdfDictionary)ReferenceNulling.Null(document, catalog, ref nulled);
        mended = edits.Writable(catalogReference.Id, mended);
        mended.Set(PdfName.Pages, rootReference);
        return attachment.Under(root, kids, edits, ref nulled);
    }

    /// <summary>
    /// Walks the tree from its root, mending each node on the way out; returns the root's count of pages. Each kid it leaves
    /// out that readers count as a page is reported in <paramref name="losses"/> at the index the damaged tree gives it, as
    /// the validation's walk counts pages (<see cref="Validation.PageTreeWalk"/>): a kid that names no page or node takes the
    /// place of a page, a page or node listed again counts its pages again, a kid that loops back to a node above it counts
    /// for nothing (#822). An array of kids that is an object of its own is walked once, as that walk walks it: a node naming
    /// it again counts its pages again, and one naming it below itself counts for nothing.
    /// </summary>
    /// <remarks>
    /// The losses are counted, not listed, a node and a reason at a time — the kids left out because they name no page, those
    /// left out because they list one again —, and reported when the node is left: at most three a node, its array named
    /// again included, so that they grow with the nodes, which are visited once each, never with the kids.
    /// </remarks>
    private static long Walk(
        PdfDocument document, PdfReference rootReference, PdfDictionary root, HashSet<int> visited, Edits edits, List<PdfRepairLoss> losses,
        ref OperationMonitor monitor)
    {
        var stack = new Stack<Frame>();

        // The pages the damaged tree counts below each page or node walked, and below each array of kids of its own walked,
        // once it is left: what a kid or a node listing it again counted. One on the path, met again, is a cycle, which counts
        // for nothing: an array opened and not yet listed is on the path.
        var listed = new Dictionary<int, long>(SeededComparer.Instance);
        var arraysListed = new Dictionary<int, long>(SeededComparer.Instance);
        var arraysOpened = new HashSet<int>(SeededComparer.Instance);

        // The index the damaged tree gives the next page it counts.
        long position = 0;
        long total = 0;
        stack.Push(Open(document, rootReference, root, arraysListed, arraysOpened, losses, ref position));

        while (stack.TryPeek(out var frame))
        {
            monitor.Check();

            if (frame.Next < frame.Kids.Count)
            {
                var at = frame.Next++;
                var item = frame.Kids[at];

                // A node or a page written in the array rather than referred to, which ISO 32000-1 forbids (7.7.3.2), is
                // made an object of its own: readers show it, and it is kept.
                if (item is PdfDictionary direct)
                {
                    item = document.AddObject(direct);
                    frame.Changed = true;
                }

                PdfDictionary? kid = null;
                long data = 0;

                if (item is not PdfReference reference || (!visited.Contains(reference.Id.Number) && (kid = KidOf(document, reference, edits, out data)) is null))
                {
                    // Not a reference, or naming no dictionary — an object the file lacks, under another generation too, which
                    // leaves its number free for an orphan to claim —: left out, a page readers count with nothing on it.
                    frame.Changed = true;
                    frame.Leave(Frame.Invalid, at, 1, ref position);
                    continue;
                }

                if (kid is null)
                {
                    // Met before: a page or a node listed again, whose pages the damaged tree counts again; or a cycle.
                    frame.Changed = true;

                    if (listed.TryGetValue(reference.Id.Number, out var again) && again > 0)
                    {
                        frame.Leave(Frame.Repeated, at, again, ref position);
                    }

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
                    if (data > 0)
                    {
                        losses.Add(DataLoss(reference.Id.Number, data, null));
                    }

                    stack.Push(Open(document, reference, kid, arraysListed, arraysOpened, losses, ref position));
                }
                else
                {
                    if (data > 0)
                    {
                        losses.Add(DataLoss(reference.Id.Number, data, position));
                    }

                    frame.Count++;
                    frame.Listed = Saturated(frame.Listed, 1);
                    listed[reference.Id.Number] = 1;
                    position = Saturated(position, 1);
                }

                continue;
            }

            _ = stack.Pop();
            frame.Report(losses);

            if (frame.Changed || frame.Node.GetInteger(PdfName.Count) != frame.Count || frame.Node.GetRaw(PdfName.Kids) is not PdfArray)
            {
                var node = edits.Writable(frame.Reference.Id, frame.Node);
                node.Set(PdfName.Kids, ToArray(frame.NewKids));
                node.Set(PdfName.Count, PdfInteger.Create(frame.Count));
            }

            listed[frame.Reference.Id.Number] = frame.Listed;

            // Left, the array is walked: met again, it counts its pages again, which the walk tells before it looks for a loop.
            if (frame.Array >= 0)
            {
                arraysListed[frame.Array] = frame.Listed;
            }

            if (stack.TryPeek(out var parentFrame))
            {
                parentFrame.Count += frame.Count;
                parentFrame.Listed = Saturated(parentFrame.Listed, frame.Listed);
            }
            else
            {
                total = frame.Count;
            }
        }

        return total;
    }

    /// <summary>
    /// The frame a node is walked in: its kids, written in it or an array of its own it names; none when it has neither, or
    /// when the array is one the walk met before — walked already, its pages counted again and reported, or on the path,
    /// where it loops and counts for nothing —, the node then written with none.
    /// </summary>
    private static Frame Open(
        PdfDocument document, PdfReference reference, PdfDictionary node, Dictionary<int, long> arraysListed, HashSet<int> arraysOpened,
        List<PdfRepairLoss> losses, ref long position)
    {
        switch (node.GetRaw(PdfName.Kids))
        {
            case PdfArray kids:
                return new Frame(reference, node, kids, -1);

            case PdfReference named when document.GetObject(named.Id) is PdfArray kids:
                var array = named.Id.Number;

                if (arraysListed.TryGetValue(array, out var again))
                {
                    var repeated = new Frame(reference, node, new PdfArray(), -1) { Changed = true, Listed = again };

                    if (again > 0)
                    {
                        losses.Add(new PdfRepairLoss(
                            PdfRepairLossKind.Page,
                            Invariant($"Page tree node {reference.Id.Number} names as its /Kids array {array}, which the tree lists already: its {again} {(again == 1 ? "page" : "pages")}, counted again from page {Saturated(position, 1)} of the damaged tree, are left out under it."),
                            null,
                            PdfPageIndex.From(PageOf(position))));
                        position = Saturated(position, again);
                    }

                    return repeated;
                }

                return arraysOpened.Add(array)
                    ? new Frame(reference, node, kids, array)
                    : new Frame(reference, node, new PdfArray(), -1) { Changed = true };

            default:
                return new Frame(reference, node, new PdfArray(), -1);
        }
    }

    /// <summary>The loss of the data object <paramref name="number"/>, a kid written as a stream, gives up.</summary>
    private static PdfRepairLoss DataLoss(int number, long data, long? page) => new(
        PdfRepairLossKind.StreamData,
        Invariant($"Object {number}, a {(page is null ? "node" : "page")} of the page tree written as a stream, is written as the dictionary it is: the {data} bytes of data it held, which no reader reads, are dropped."),
        null,
        PdfPageIndex.From(PageOf(page)));

    /// <summary>A page index as <see cref="PdfRepairLoss.PageIndex"/> gives it: none past an <see langword="int"/>'s greatest.</summary>
    private static int? PageOf(long? page) => page is { } index && index <= int.MaxValue ? (int)index : null;

    private static string Invariant(FormattableString text) => FormattableString.Invariant(text);

    /// <summary>The sum of two counts of pages, at most <see cref="long.MaxValue"/>: a tree listing nodes again counts past it.</summary>
    private static long Saturated(long count, long more) => count > long.MaxValue - more ? long.MaxValue : count + more;

    /// <summary>
    /// The dictionary a kid names; for a page or a node written as a stream — a dictionary the producer gave <c>stream</c>
    /// and <c>endstream</c>, which the reader reads in its place —, its dictionary, written from now on as the dictionary it
    /// is, with the length of the data it gives up in <paramref name="data"/>; null for anything else.
    /// </summary>
    private static PdfDictionary? KidOf(PdfDocument document, PdfReference reference, Edits edits, out long data)
    {
        data = 0;

        switch (document.GetObject(reference.Id))
        {
            case PdfDictionary kid:
                return kid;

            case PdfStream stream when stream.Dictionary.GetName(PdfName.Type) is { } type && (type == PdfName.Page || type == PdfName.Pages):
                var dictionary = edits.Writable(reference.Id, stream.Dictionary);
                data = stream.Data.Length;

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
    /// Attaches at the root's end the pages nothing in the tree reaches, in the order the file holds them: those
    /// <paramref name="named"/> holds — those the plan's remedies name —, always; and, where <paramref name="everyOrphan"/>
    /// says so, every other page the orphan rule takes for one — of <c>/Type /Page</c> with a <c>/Parent</c> or a
    /// <c>/Contents</c> as the file writes it, before a remedy nulled either, read whole — but those
    /// <paramref name="removed"/> holds. Returns the pages attached, null for none.
    /// </summary>
    /// <remarks>
    /// The root is recorded with its <c>/Count</c>, and the pages as <see cref="PageReattachment"/> holds them (<see cref="Attachment"/>).
    /// </remarks>
    private static PageReattachment? Reattach(
        PdfDocument document, PdfReference rootReference, long pages, HashSet<int> visited, HashSet<int>? named, bool everyOrphan,
        HashSet<int> removed, Edits edits, List<PdfRepairLoss> losses, ref int nulled, ref OperationMonitor monitor)
    {
        var attachment = new Attachment(document, rootReference);

        foreach (var (number, generation) in InFileOrder(document, ref monitor))
        {
            monitor.Check();

            var isNamed = named?.Contains(number) == true;

            if (visited.Contains(number) || (!isNamed && (!everyOrphan || removed.Contains(number))))
            {
                continue;
            }

            var id = new PdfObjectId(number, generation);

            if (document.GetObject(id) is PdfDictionary page && page.GetName(PdfName.Type) == PdfName.Page &&
                (isNamed || (document.Reader.GetObject(id) is PdfDictionary written &&
                    (written.ContainsKey(PdfName.Parent) || written.ContainsKey(PdfName.Contents)) && !document.Reader.IsCutAtLimit(number))))
            {
                if (attachment.Add(id, page, edits, ref nulled, ref monitor) && PageOf(pages + attachment.Count - 1) is { } index)
                {
                    losses.Add(LossAccounting.PageLoss(index));
                }
            }
        }

        if (attachment.Count == 0)
        {
            return null;
        }

        var root = edits.Writable(rootReference.Id, (PdfDictionary)document.GetObject(rootReference.Id));
        var kids = root.GetRaw(PdfName.Kids) as PdfArray is { IsReadOnly: false } writable ? writable : CopyOf(root.GetRaw(PdfName.Kids) as PdfArray);
        root.Set(PdfName.Kids, kids);
        root.Set(PdfName.Count, PdfInteger.Create(pages + attachment.Count));
        return attachment.Under(root, kids, edits, ref nulled);
    }

    /// <summary>The objects of the index in the order the file holds them: by offset, an object stream's members where the stream lies.</summary>
    internal static List<(int Number, int Generation)> InFileOrder(PdfDocument document, ref OperationMonitor monitor)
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
    /// The pages a remedy attaches under a root, gathered for a <see cref="PageReattachment"/>, which says how they are held. A
    /// page the change set or the repair's own edits record is attached as that edit, a copy of it in <see cref="Edits"/>
    /// given its new <c>/Parent</c> and what it inherited; any other is written from the file by the save, its inherited
    /// attributes resolved here, once a node (<see cref="Inheritance"/>).
    /// </summary>
    /// <remarks>
    /// A reference to nothing in the array of content streams a page holds itself is left out of the page written, as the
    /// remedy for one leaves it out (<see cref="ReferenceNulling"/>), and counted with the references the remedies took out:
    /// from the edit here, and by the save from a page written from the file, which notes only the page's number (#851). An
    /// array of content streams stored as an object of its own that a page names is left out of the same way, noted by its
    /// number and counted once, however many pages name it (#859). A page that draws with a reference to nothing — its
    /// content, or a resource, its own or inherited — as the file holds it is reported lost by the remedy at the index the
    /// root gives it, the analysis having reached no page to place its finding on (#841, #851): what another remedy took out
    /// of the page, or of a node it inherits from, first, is lost all the same (#861).
    /// </remarks>
    private sealed class Attachment(PdfDocument document, PdfReference parent)
    {
        private readonly Inheritance _inheritance = new(document, share: true);

        /// <summary>
        /// What the nodes give the pages as the file holds them, before a remedy took a reference to nothing out of one: what a
        /// page lost is told from it (#861).
        /// </summary>
        private readonly Inheritance _filed = new(document, share: false, filed: true);

        private readonly List<PdfObjectId> _attached = [];
        private readonly List<PdfObjectId> _rewritten = [];

        /// <summary>The pages of <see cref="_rewritten"/> whose <c>/Contents</c> array holds a reference to nothing, by number.</summary>
        private readonly List<int> _leftOut = [];

        /// <summary>
        /// The arrays of content streams stored as objects of their own that the pages name and that hold a reference to
        /// nothing, written from the file without them (#859): one entry an array, however many pages name it.
        /// </summary>
        private readonly HashSet<PdfObjectId> _stored = [];

        /// <summary>
        /// Whether each object an array of content streams or a resources dictionary is that the pages name holds a reference
        /// to nothing, as the file holds it, looked through once a repair: many pages may name one.
        /// </summary>
        private readonly Dictionary<PdfObjectId, bool> _held = [];

        /// <summary>
        /// Whether the resources each node gives its pages, as the file holds them, hold a reference to nothing, by node, looked
        /// through once a repair: many pages may take them from one.
        /// </summary>
        private readonly Dictionary<PdfObjectId, bool> _gives = [];

        /// <summary>The dictionary each page is put together in, as the save writes it, to look for a UTF-8 text string.</summary>
        private readonly PageScratch _scratch = new();

        private PdfObjectId? _firstUtf8;

        /// <summary>Gets the number of pages attached.</summary>
        public int Count => _attached.Count;

        /// <summary>
        /// Attaches <paramref name="page"/>, object <paramref name="id"/>, after those attached before, counting in
        /// <paramref name="nulled"/> the references to nothing its array of content streams leaves out. Returns whether the
        /// page as the file holds it — what its nodes give it included — draws with a reference to nothing.
        /// </summary>
        public bool Add(PdfObjectId id, PdfDictionary page, Edits edits, ref int nulled, ref OperationMonitor monitor)
        {
            _attached.Add(id);

            // The repair's own edits hold no page nothing reaches when it is attached — the walk edits what it visits, a lost
            // root's catalog is mended after its pages are gathered —: the second test is defensive, so that a page a step
            // before this one came to edit is attached as that edit, as Under attaches one edited after.
            if (document.Changes?.TryGet(id.Number, out _) == true || edits.Holds(id.Number))
            {
                // What the page lost is told from the page as the file holds it, which the remedy that made the edit may have
                // taken the references to nothing out of already, without placing the loss on a page the tree did not reach.
                var lost = DrawsWithNothing(document.Reader.GetObject(id) as PdfDictionary ?? page, ref monitor);
                var edit = AttachEdit(id, page, edits, ref monitor);
                LeaveOut(edit, ref nulled);
                LeaveOutOfStored(edit.GetRaw(PdfName.Contents), ref nulled);
                return lost;
            }

            _inheritance.Resolve(page, ref monitor);
            _rewritten.Add(id);

            if (page.GetRaw(PdfName.Contents) is PdfArray contents && ReferenceNulling.Dangling(document, contents) is > 0 and var dangling)
            {
                nulled += dangling;
                _leftOut.Add(id.Number);
            }

            LeaveOutOfStored(page.GetRaw(PdfName.Contents), ref nulled);

            // Put together whole, its inherited values made objects of their own where they weigh (Inheritance), so that the
            // save finds each made. The version a save writes follows a UTF-8 text string in what it writes: the first page,
            // by number, that holds one as written is all it needs.
            var put = _scratch.Take(PageReattachment.Room(page));
            PutTogether(page, put);

            if (!(_firstUtf8 is { } known && known.Number < id.Number) && PdfVersionRequirements.HoldsUtf8Text(put))
            {
                _firstUtf8 = id;
            }

            return DrawsWithNothing(page, ref monitor);
        }

        /// <summary>
        /// Gives the pages attached under <paramref name="root"/>, after the kids of its <paramref name="kids"/>. A page the
        /// repair's own edits came to record after it was attached — a catalog typed as a page, which a lost root's remedy
        /// mends — is attached as that edit, as the save writes it in place of the page, the references to nothing it left
        /// out counted once in <paramref name="nulled"/>.
        /// </summary>
        public PageReattachment Under(PdfDictionary root, PdfArray kids, Edits edits, ref int nulled)
        {
            var monitor = default(OperationMonitor);
            var edited = false;

            for (var index = _rewritten.Count - 1; index >= 0; index--)
            {
                var id = _rewritten[index];

                if (edits.Holds(id.Number) && document.GetObject(id) is PdfDictionary page)
                {
                    // The edit is the catalog's, which left out of its content array the references to nothing that were counted
                    // when the page was attached, and counted them again (ReferenceNulling.Null).
                    if (_leftOut.Remove(id.Number))
                    {
                        nulled -= ReferenceNulling.Dangling(document, (PdfArray)page.GetRaw(PdfName.Contents)!);
                    }

                    // Resolved when it was attached: no object is read up its chain again.
                    _ = AttachEdit(id, page, edits, ref monitor);
                    _rewritten.RemoveAt(index);
                    edited |= _firstUtf8 == id;
                }
            }

            var rewritten = new PdfObjectId[_rewritten.Count + _stored.Count];
            _rewritten.CopyTo(rewritten);
            _stored.CopyTo(rewritten, _rewritten.Count);
            Array.Sort(rewritten, static (left, right) => left.Number.CompareTo(right.Number));
            var leftOut = _leftOut.ToArray();
            Array.Sort(leftOut);

            if (edited)
            {
                // The first page that held a UTF-8 text string is an edit now, which the save looks through with the others.
                _firstUtf8 = FirstUtf8(rewritten);
            }

            return new PageReattachment(parent, root, kids, [.. _attached], rewritten, leftOut, _inheritance, _firstUtf8);
        }

        /// <summary>The first of <paramref name="rewritten"/>, ordered by number, that holds a UTF-8 text string as written; null for none.</summary>
        private PdfObjectId? FirstUtf8(PdfObjectId[] rewritten)
        {
            foreach (var id in rewritten)
            {
                if (document.GetObject(id) is PdfDictionary page)
                {
                    var put = _scratch.Take(PageReattachment.Room(page));
                    PutTogether(page, put);

                    if (PdfVersionRequirements.HoldsUtf8Text(put))
                    {
                        return id;
                    }
                }
            }

            return null;
        }

        /// <summary>Attaches the edit recorded for <paramref name="page"/>: what it inherited through its own parents, and its new parent.</summary>
        private PdfDictionary AttachEdit(PdfObjectId id, PdfDictionary page, Edits edits, ref OperationMonitor monitor)
        {
            var copy = edits.Writable(id, page);
            _inheritance.Give(page, copy, ref monitor);
            copy.Set(PdfName.Parent, parent);
            return copy;
        }

        /// <summary>Leaves out of <paramref name="edit"/>'s array of content streams each reference to nothing, counted in <paramref name="nulled"/>.</summary>
        private void LeaveOut(PdfDictionary edit, ref int nulled)
        {
            if (edit.GetRaw(PdfName.Contents) is PdfArray contents && ReferenceNulling.LeaveOutOfContentArray(document, contents, ref nulled) is { } kept)
            {
                edit.Set(PdfName.Contents, kept);
            }
        }

        /// <summary>
        /// Notes, for the save to write without them, the array of content streams stored as an object of its own that
        /// <paramref name="contents"/>, a page's <c>/Contents</c>, names, where it holds references to nothing, counted once an
        /// array in <paramref name="nulled"/> (#859). One the change set records — another remedy's edit — has them left out of
        /// the edit, which the save writes in its place.
        /// </summary>
        private void LeaveOutOfStored(PdfObject? contents, ref int nulled)
        {
            if (contents is not PdfReference stored || !Holds(stored) || _stored.Contains(stored.Id))
            {
                return;
            }

            if (document.Changes?.TryGet(stored.Id.Number, out var change) == true)
            {
                if (change.Value is PdfArray edit && ReferenceNulling.LeaveOutOfContentArray(document, edit, ref nulled) is { } kept)
                {
                    document.SetObject(change.Id, kept);
                }

                return;
            }

            if (document.Reader.GetObject(stored.Id) is PdfArray array)
            {
                nulled += ReferenceNulling.Dangling(document, array);
                _ = _stored.Add(stored.Id);
            }
        }

        /// <summary>
        /// Whether <paramref name="page"/>, as the file holds it, draws with a reference to nothing: its <c>/Contents</c> — a
        /// stream, or an array of them, written in the page or an object of its own — or its <c>/Resources</c> — written in the
        /// page or an object of its own, or what its nodes give it as the file holds them, before a remedy took the reference
        /// out of one (#861).
        /// </summary>
        private bool DrawsWithNothing(PdfDictionary page, ref OperationMonitor monitor)
        {
            if (Holds(page.GetRaw(PdfName.Contents)))
            {
                return true;
            }

            if (page.ContainsKey(PdfName.Resources))
            {
                return Holds(page.GetRaw(PdfName.Resources));
            }

            if (_filed.Giver(page, 0, ref monitor) is not { Number: > 0 } giver)
            {
                return false;
            }

            if (!_gives.TryGetValue(giver, out var gives))
            {
                gives = document.Reader.GetObject(giver) is PdfDictionary node && Holds(node.GetRaw(PdfName.Resources));
                _gives.Add(giver, gives);
            }

            return gives;
        }

        /// <summary>
        /// Whether <paramref name="value"/> is, or holds among its direct values, a reference to nothing; one that names an
        /// array or a dictionary, whether that holds one as the file holds it, looked through once a repair (<see cref="_held"/>).
        /// </summary>
        private bool Holds(PdfObject? value)
        {
            if (value is not PdfReference reference || ReferenceNulling.Dangles(document, reference))
            {
                return value is not null && ReferenceNulling.Holds(document, value);
            }

            if (!_held.TryGetValue(reference.Id, out var holds))
            {
                var named = document.Reader.GetObject(reference.Id);
                holds = named is PdfArray or PdfDictionary && ReferenceNulling.Holds(document, named);
                _held.Add(reference.Id, holds);
            }

            return holds;
        }

        /// <summary>Puts <paramref name="page"/> together in <paramref name="put"/> as the save writes it, but for its new parent.</summary>
        private void PutTogether(PdfDictionary page, PdfDictionary put)
        {
            foreach (var (key, value) in page)
            {
                put.Set(key, value);
            }

            ((IPageAttachment)_inheritance).Give(page, put);
        }
    }

    /// <summary>
    /// What each node of the tree as read gives its pages through inheritance — resources, media box, crop box, rotation —,
    /// each node resolved once: a page takes a key from the first of its parents, followed through <c>/Parent</c>, that gives
    /// it. Many pages under one long chain walk it once, so that the work follows the nodes, not pages times depth. A chain
    /// that loops, which ISO 32000 forbids, gives each node of the loop the first value met going up from it, once round the
    /// loop: an answer that depends on the node alone, not on where a page entered the loop, and so is kept like any other.
    /// </summary>
    /// <remarks>
    /// <para>
    /// What it keeps of a node is, for each key, the identifier of the node that gives it — never the value, which the node
    /// holds and is read from when a page takes it —, so that its memory is some fifty bytes a node resolved, whatever the
    /// nodes hold (#849). A save reads from it the pages a repair attached (<see cref="IPageAttachment"/>).
    /// </para>
    /// <para>
    /// Where it <c>share</c>s, a value written in a node that weighs more than <see cref="SharedWeight"/> is written once, an
    /// object of its own, and each page that takes it names that object (#853): copied into each page, one large
    /// <c>/Resources</c> above many pages would make the output their number times its size. A smaller value, a media box or
    /// a rotation, is copied as it was. The object's number is reserved when the first page takes the value, the change set
    /// recording it as <c>null</c>, and the value is read from the node when the save, or a read of the document, comes to it
    /// (<see cref="IPageAttachment.Shared"/>): what is kept is the number and where the value lies — some hundred bytes a
    /// value, whatever it holds —, never the value, as for the pages. The numbers are reserved in the order the pages take
    /// the values, the file's, so that the same file gives the same numbers (invariant 6); a page attached is put together
    /// when it is (<see cref="Attachment.Add"/>), so that the save finds each reserved.
    /// </para>
    /// <para>
    /// Where it reads the nodes as <c>filed</c>, it reads them from the reader, as the file holds them, not as the change set
    /// records them: a remedy that took a reference to nothing out of a node's resources does not hide from it what a page
    /// lost (#861). It then serves only to tell which node gives a page a key (<see cref="Giver"/>).
    /// </para>
    /// </remarks>
    private sealed class Inheritance(PdfDocument document, bool share, bool filed = false) : IPageAttachment
    {
        /// <summary>
        /// The weight, in about the bytes it writes, past which a value a node gives is written as an object of its own: four
        /// numbers of a media box, or a small resources dictionary naming its fonts, weigh less. Any bound keeps the output
        /// linear in the file, each page copying at most four values of this weight; this one keeps a page's copies within a
        /// few times the some forty bytes the smallest page and its row in the index take in the file it was read from, and
        /// keeps inline what a page commonly inherits.
        /// </summary>
        private const int SharedWeight = 64;

        private readonly Dictionary<PdfObjectId, Givers> _given = [];

        /// <summary>
        /// The values past <see cref="SharedWeight"/> a node gives, each the number of the object of its own it is written as,
        /// 0 for none, by the node, in the order of <see cref="Inherited"/>; null where the values are not shared.
        /// </summary>
        private readonly Dictionary<PdfObjectId, int[]>? _shared = share ? [] : null;

        /// <summary>The numbers reserved, ascending as they were given, each with the node and the key whose value it is written with.</summary>
        private readonly List<(int Number, PdfObjectId Giver, int Key)> _reserved = [];

        /// <summary>
        /// Gives the value object <paramref name="number"/> stands for, when it is one reserved for a value that weighs, read
        /// from the node that gives it as recorded; null for any other number.
        /// </summary>
        public PdfObject? Shared(int number)
        {
            var low = 0;
            var high = _reserved.Count - 1;

            while (low <= high)
            {
                var middle = low + ((high - low) >> 1);
                var (found, giver, key) = _reserved[middle];

                if (found == number)
                {
                    // The node held the value when the number was reserved; a node edited since is read as it is now.
                    return document.GetRecorded(giver) is PdfDictionary node && node.GetRaw(Inherited[key]) is { } value ? value : PdfNull.Instance;
                }

                if (found < number)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle - 1;
                }
            }

            return null;
        }

        /// <summary>Writes into <paramref name="copy"/> each inherited key <paramref name="page"/> lacks and its parents give.</summary>
        public void Give(PdfDictionary page, PdfDictionary copy, ref OperationMonitor monitor)
        {
            if (page.GetRaw(PdfName.Parent) is PdfReference parent)
            {
                Take(page, Of(parent.Id, ref monitor), copy, recorded: false);
            }
        }

        /// <summary>
        /// The node that gives <paramref name="page"/> the key at <paramref name="key"/> in <see cref="Inherited"/>, which it
        /// lacks: the first of its parents that has it; default for none.
        /// </summary>
        public PdfObjectId Giver(PdfDictionary page, int key, ref OperationMonitor monitor) =>
            page.GetRaw(PdfName.Parent) is PdfReference parent ? Of(parent.Id, ref monitor)[key] : default;

        /// <summary>Resolves what <paramref name="page"/>'s parents give it, for a save to write later (<see cref="IPageAttachment.Give"/>).</summary>
        public void Resolve(PdfDictionary page, ref OperationMonitor monitor)
        {
            if (page.GetRaw(PdfName.Parent) is PdfReference parent)
            {
                _ = Of(parent.Id, ref monitor);
            }
        }

        /// <inheritdoc/>
        /// <remarks>
        /// The page's parent was resolved by <see cref="Resolve"/>; a node that gives a key is read as recorded — the root
        /// without the pages attached to it, which reading it as written would copy (<see cref="PdfDocument.GetRecorded"/>).
        /// </remarks>
        void IPageAttachment.Give(PdfDictionary page, PdfDictionary written)
        {
            if (page.GetRaw(PdfName.Parent) is PdfReference parent && _given.TryGetValue(parent.Id, out var givers))
            {
                Take(page, givers, written, recorded: true);
            }
        }

        /// <inheritdoc/>
        /// <remarks>The references were counted when the page was attached (<see cref="Attachment.Add"/>).</remarks>
        PdfArray IPageAttachment.LeaveOut(PdfArray contents)
        {
            var counted = 0;
            return ReferenceNulling.LeaveOutOfContentArray(document, contents, ref counted) ?? contents;
        }

        /// <summary>
        /// Writes into <paramref name="copy"/> each key <paramref name="page"/> lacks that a node of <paramref name="givers"/>
        /// gives, each node read as the document reads it, or as <paramref name="recorded"/>.
        /// </summary>
        private void Take(PdfDictionary page, Givers givers, PdfDictionary copy, bool recorded)
        {
            for (var index = 0; index < Inherited.Length; index++)
            {
                if (givers[index] is { Number: > 0 } giver && !page.ContainsKey(Inherited[index]) && Value(giver, index, recorded) is { } value)
                {
                    copy.Set(Inherited[index], value);
                }
            }
        }

        /// <summary>
        /// The value of the key at <paramref name="key"/> in <see cref="Inherited"/> that <paramref name="giver"/> gives a page,
        /// the node read as the document reads it, or as <paramref name="recorded"/>: the value it holds, or the reference to
        /// the object of its own that one past <see cref="SharedWeight"/> is written as, made the first time; null for none.
        /// </summary>
        private PdfObject? Value(PdfObjectId giver, int key, bool recorded)
        {
            int[]? shared = null;

            if (_shared is not null && _shared.TryGetValue(giver, out shared) && shared[key] > 0)
            {
                return new PdfReference(new PdfObjectId(shared[key], 0), document.ObjectSource);
            }

            if ((recorded ? document.GetRecorded(giver) : document.GetObject(giver)) is not PdfDictionary node || node.GetRaw(Inherited[key]) is not { } value)
            {
                return null;
            }

            var left = SharedWeight;

            if (_shared is null || Fits(value, ref left))
            {
                return value;
            }

            if (shared is null)
            {
                shared = new int[InheritedCount];
                _shared.Add(giver, shared);
            }

            // The number reserved, recorded null until the save reads the value from the node.
            var reserved = document.AddObject(PdfNull.Instance);
            shared[key] = reserved.Id.Number;
            _reserved.Add((reserved.Id.Number, giver, key));
            return reserved;
        }

        /// <summary>
        /// Takes from <paramref name="left"/> what <paramref name="value"/> weighs, in about the bytes it writes; returns
        /// whether it fits, weighing no more than <paramref name="left"/> was, the weighing stopped as soon as it does not.
        /// </summary>
        // Each item weighs one at least, so that no more than SharedWeight items are weighed — a key that takes the weight past
        // the bound is followed by its value, which then does not fit —; the containers walked are direct values a parsed
        // object holds, whose depth the reader bounds (PdfLimit.NestingDepth).
        private static bool Fits(PdfObject value, ref int left)
        {
            left -= value switch
            {
                PdfString text => text.Length + 2,
                PdfName name => name.Value.Length + 1,
                PdfArray => 2,
                PdfDictionary => 4,
                _ => 8,
            };

            if (left < 0)
            {
                return false;
            }

            switch (value)
            {
                case PdfArray array:
                    for (var index = 0; index < array.Count; index++)
                    {
                        if (!Fits(array[index], ref left))
                        {
                            return false;
                        }
                    }

                    return true;

                case PdfDictionary dictionary:
                    foreach (var (name, item) in dictionary)
                    {
                        left -= name.Value.Length + 1;

                        if (!Fits(item, ref left))
                        {
                            return false;
                        }
                    }

                    return true;

                default:
                    return true;
            }
        }

        /// <summary>
        /// What the node <paramref name="start"/> gives, its own values or its parents', the token checked once an object read
        /// up the chain. Each node met is resolved and kept, so that a node is read once a repair.
        /// </summary>
        private Givers Of(PdfObjectId start, ref OperationMonitor monitor)
        {
            var path = new List<(PdfObjectId Id, PdfDictionary Node)>();
            var onPath = new HashSet<PdfObjectId>();
            var above = default(Givers);
            var id = start;

            // Where the loop starts on the path; past its end for none.
            var loop = 0;

            // Up to a node already resolved, the top, or where the chain loops or names no dictionary.
            while (true)
            {
                if (_given.TryGetValue(id, out var known))
                {
                    above = known;
                    break;
                }

                if (!onPath.Add(id))
                {
                    // The loop closes at a node of the path: the nodes from it on are the loop.
                    loop = 0;

                    while (path[loop].Id != id)
                    {
                        loop++;
                    }

                    break;
                }

                monitor.Check();

                if ((filed ? document.Reader.GetObject(id) : document.GetObject(id)) is not PdfDictionary node)
                {
                    break;
                }

                path.Add((id, node));
                loop = path.Count;

                if (node.GetRaw(PdfName.Parent) is not PdfReference parent)
                {
                    break;
                }

                id = parent.Id;
            }

            if (loop < path.Count)
            {
                above = Round(path, loop);
            }

            // Down again, each node below the loop or the top resolved from its own values and what is above it.
            for (var index = loop - 1; index >= 0; index--)
            {
                var (nodeId, node) = path[index];
                var given = default(Givers);

                for (var key = 0; key < Inherited.Length; key++)
                {
                    given[key] = node.ContainsKey(Inherited[key]) ? nodeId : above[key];
                }

                _given[nodeId] = given;
                above = given;
            }

            return above;
        }

        /// <summary>
        /// Resolves and keeps each node of the loop <paramref name="path"/> holds from <paramref name="loop"/> on, each giving a
        /// key the first node that has it going up from itself; returns what the first of them gives. Twice round the loop,
        /// from its top down, so that each node has seen every other: linear in its length.
        /// </summary>
        private Givers Round(List<(PdfObjectId Id, PdfDictionary Node)> path, int loop)
        {
            var length = path.Count - loop;
            var next = default(Givers);
            var first = default(Givers);

            for (var step = (2 * length) - 1; step >= 0; step--)
            {
                var (nodeId, node) = path[loop + (step % length)];

                for (var key = 0; key < Inherited.Length; key++)
                {
                    next[key] = node.ContainsKey(Inherited[key]) ? nodeId : next[key];
                }

                if (step < length)
                {
                    _given[nodeId] = next;
                    first = next;
                }
            }

            return first;
        }

        /// <summary>For each inherited key, in the order of <see cref="Inherited"/>, the node that gives it; default for none.</summary>
        [InlineArray(InheritedCount)]
        private struct Givers
        {
            private PdfObjectId _element;
        }
    }

    /// <summary>
    /// A node being walked: its kids as read, the array of its own they are when they are one, those it keeps, the pages
    /// counted under them, the pages the damaged tree counts under them, and the kids it leaves out, counted by reason.
    /// </summary>
    private sealed class Frame(PdfReference reference, PdfDictionary node, PdfArray kids, int array)
    {
        public const int Invalid = 0;
        public const int Repeated = 1;

        private readonly (long Kids, long Pages, int FirstKid, long FirstPage)[] _left = new (long, long, int, long)[2];

        public PdfReference Reference { get; } = reference;

        public PdfDictionary Node { get; } = node;

        public PdfArray Kids { get; } = kids;

        /// <summary>Gets the number of the array of kids of its own the node names, walked in this frame; −1 for none.</summary>
        public int Array { get; } = array;

        public List<PdfObject> NewKids { get; } = [];

        public int Next { get; set; }

        public long Count { get; set; }

        public long Listed { get; set; }

        public bool Changed { get; set; }

        /// <summary>
        /// Counts the kid at <paramref name="kid"/>, left out for <paramref name="reason"/>, which the damaged tree counts as
        /// <paramref name="pages"/> pages from <paramref name="position"/>, and moves it past them.
        /// </summary>
        public void Leave(int reason, int kid, long pages, ref long position)
        {
            var left = _left[reason];
            _left[reason] = left.Kids == 0 ? (1, pages, kid, position) : (left.Kids + 1, Saturated(left.Pages, pages), left.FirstKid, left.FirstPage);
            Listed = Saturated(Listed, pages);
            position = Saturated(position, pages);
        }

        /// <summary>Reports the kids left out, one loss a reason.</summary>
        public void Report(List<PdfRepairLoss> losses)
        {
            for (var reason = Invalid; reason <= Repeated; reason++)
            {
                var (count, pages, firstKid, firstPage) = _left[reason];

                if (count == 0)
                {
                    continue;
                }

                var what = reason == Invalid
                    ? (count == 1 ? "what names no page or node the file holds, which readers count as a page with nothing on it" : "name no page or node the file holds, which readers count as pages with nothing on them")
                    : (count == 1 ? "a page or a node the tree lists already, whose pages readers count again" : "list a page or a node the tree lists already, whose pages readers count again");
                var counted = pages == 1 ? Invariant($"page {Saturated(firstPage, 1)}") : Invariant($"{pages} pages from page {Saturated(firstPage, 1)}");
                losses.Add(new PdfRepairLoss(
                    PdfRepairLossKind.Page,
                    count == 1
                        ? Invariant($"Page tree node {Reference.Id.Number} lists under /Kids[{firstKid}] {what}, counted as {counted} of the damaged tree: the tree derived again leaves it out.")
                        : Invariant($"Page tree node {Reference.Id.Number} lists {count} kids, the first under /Kids[{firstKid}], that {what}, counted as {counted} of the damaged tree: the tree derived again leaves them out."),
                    null,
                    PdfPageIndex.From(PageOf(firstPage))));
            }
        }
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

        /// <summary>Whether an edit of object <paramref name="number"/> is recorded.</summary>
        public bool Holds(int number) => _copies.ContainsKey(number);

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
