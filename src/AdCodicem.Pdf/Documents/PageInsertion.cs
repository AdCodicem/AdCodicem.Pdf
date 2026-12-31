using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Inserts pages of another document into a document, in place (#1038, ADR 63): an assembly of two parts — the document,
/// kept where it is, and the pages inserted, copied — written into the document's change set, which the save writes in
/// either mode.
/// </summary>
/// <remarks>
/// <para>
/// <b>Two parts.</b> The merges of the catalog run as an assembly's (<see cref="CatalogAssembly"/>), every policy with them:
/// the document is the base part, its objects their own targets (<see cref="PdfObjectCopier.InPlace"/>), never read nor
/// written again; the pages inserted are the second part, copied with what they reach into new objects
/// (<see cref="ChangeSetOutput"/>). The parts list the document's pages, then the pages inserted (<see cref="Pages"/>),
/// which land among them at the index given.
/// </para>
/// <para>
/// <b>Untouched until done.</b> What the copy and the merges write is held until every part is written, then recorded at
/// once with the pages put in the tree, so that a refusal — a policy, a guard, a source that cannot be copied — leaves the
/// document as it was.
/// </para>
/// <para>
/// <b>The data stays in the source.</b> A stream copied keeps its data where the source holds it, read when the document is
/// saved or read: the source must stay open, and its file unchanged, while the document is used
/// (<see cref="PdfChangeSet.Sources"/>).
/// </para>
/// <para>
/// <b>Nothing left behind.</b> Each insertion writes the document's outline and its name and number trees anew: what an
/// earlier one wrote that nothing reaches any longer is forgotten (<see cref="PdfChangeSet.ForgetUnreached"/>), so that the
/// edits grow with the pages inserted, not with the insertions made.
/// </para>
/// </remarks>
internal static class PageInsertion
{
    /// <summary>
    /// Inserts pages <paramref name="pages"/> of <paramref name="source"/> into <paramref name="document"/>, at
    /// <paramref name="index"/>, under <paramref name="settings"/>.
    /// </summary>
    /// <param name="document">The document, its page tree one an edit can change (<paramref name="list"/>).</param>
    /// <param name="list">The document's pages as its tree lists them.</param>
    /// <param name="state">The document's state of edits when <paramref name="list"/> was listed (<see cref="PdfDocument.ChangeState"/>).</param>
    /// <param name="editor">The editor of the document's page tree, its place for the pages checked.</param>
    /// <param name="index">Where the first page inserted goes.</param>
    /// <param name="source">The document the pages come from.</param>
    /// <param name="pages">The pages of <paramref name="source"/> inserted, counted from 0, in order.</param>
    /// <param name="part">The part's title and where its outline goes.</param>
    /// <param name="settings">The merges' policies.</param>
    /// <returns>The pages put in the tree, in order, by their slots.</returns>
    /// <exception cref="PdfEncryptedException">Either document is encrypted.</exception>
    /// <exception cref="PdfSignatureInvalidationException">The policy for signed or certified parts refuses the pages.</exception>
    /// <exception cref="InvalidOperationException">The document was edited while it was read, from a callback.</exception>
    public static PageList.Slot[] Insert(
        PdfDocument document,
        PageList list,
        long state,
        PageTreeEditor editor,
        int index,
        PdfDocument source,
        int[] pages,
        PdfAssemblyPartOptions part,
        AssemblySettings settings)
    {
        if (document.IsEncrypted || source.IsEncrypted)
        {
            throw new PdfEncryptedException("A document is encrypted: copying pages needs the file key to write its strings and streams back, which the library cannot use yet.");
        }

        if (document.Trailer.GetRaw(PdfName.Root) is not PdfReference { Id: var catalogId } || document.Catalog is not { } catalog)
        {
            throw new InvalidOperationException(
                "The trailer's /Root is no reference to a catalog dictionary: an insertion could not write the catalog back with what the pages bring.");
        }

        var monitor = new OperationMonitor(CancellationToken.None);
        var depth = Math.Max(2, document.Reader.Guard.Bound(PdfLimit.NestingDepth));
        var sink = new ChangeSetOutput(document, depth);

        // The numbers the file names are scanned before any walk: the pages' numbers, taken first, start above them.
        var targets = new PdfObjectId[pages.Length];

        for (var i = 0; i < targets.Length; i++)
        {
            targets[i] = sink.Reserve();
        }

        var node = editor.Target(index);
        var entries = new List<PdfOperationEntry>();
        (int Version, string Cause) need;
        var output = new Pages(list, targets, index);
        var started = 0;
        var walked = 0;
        var reading = false;

        try
        {
            // The document is read as it stands, its change set aside of nothing: no operation of its own is begun, which
            // would refuse the edit this is, only a walk of its reader.
            document.Reader.BeginOperation(monitor);
            reading = true;
            document.Reader.BeginWalk("insert");
            PageAssemblyWriter.Begin(source, monitor, ref started, ref walked);

            // The pages are checked against the tree as the settled index gives it, and their signatures against the policy,
            // before anything is written; the search read every page's annotations, so the copy starts a walk of its own.
            PageAssemblyWriter.Check(source, pages, "part");
            var found = PartSignaturePolicy.Find(source, pages, new PartSignatures.Reads(), PagesTaken.ToInsert, settings);
            DocumentRewriter.ThrowIfCut(source.Reader, source.Reader.WalkCutsAtBegin);
            source.Reader.EndWalk();
            source.Reader.BeginWalk("insert");

            need = Write(document, source, catalog, catalogId, list.NodeAt(node), pages, part, settings, sink, output, entries, PartSignaturePolicy.Inserting(found, settings));
        }
        finally
        {
            PageAssemblyWriter.End([source], started, walked);

            if (reading)
            {
                document.Reader.EndWalk();
                document.Reader.EndOperation();
            }
        }

        // A caller's callback that edited the document while it was read, as a source of its own reading a file can, changed
        // what the copy was made against: nothing is recorded.
        if (document.ChangeState != state)
        {
            throw new InvalidOperationException(
                "The document changed while pages were inserted into it: the edit was made while it was read, from a callback. Nothing was inserted.");
        }

        // Every part written: the objects recorded at once, the pages put in the tree, what the merges found reported.
        sink.Commit();
        var kids = new PdfReference[targets.Length];
        var slots = new PageList.Slot[targets.Length];

        for (var i = 0; i < targets.Length; i++)
        {
            kids[i] = document.ReferenceTo(targets[i]);
            slots[i] = new PageList.Slot(targets[i], -1, node);
        }

        _ = editor.PutIn(index, kids);
        document.ReadFrom(source);
        document.Require(need.Version, $"in the document the pages inserted come from, {need.Cause}");
        document.ForgetUnreached();

        foreach (var entry in entries)
        {
            document.Report(entry);
        }

        return slots;
    }

    /// <summary>Writes the two parts into <paramref name="sink"/>, the merges of the catalog with them.</summary>
    /// <returns>The version the pages inserted need, and what needs it: the save raises the version it writes to it.</returns>
    private static (int Version, string Cause) Write(
        PdfDocument document,
        PdfDocument source,
        PdfDictionary catalog,
        PdfObjectId catalogId,
        PageList.Node node,
        int[] pages,
        PdfAssemblyPartOptions part,
        AssemblySettings settings,
        ChangeSetOutput sink,
        Pages output,
        List<PdfOperationEntry> entries,
        PartSignaturePolicy signatures)
    {
        var count = output.Count - pages.Length;
        var own = new int[count];

        for (var i = 0; i < own.Length; i++)
        {
            own[i] = i;
        }

        // The version the document is saved at rises to the one the pages need: the save raises it, and says so.
        var declared = PdfVersionRequirements.Least(document, crossReferenceStreams: false, new PdfDiagnostics(), out _, out _);
        var need = VersionNeed.Of(source);
        var merges = CatalogAssembly.Table(settings);
        var built = new CatalogOutput(sink, objectStreams: false, output, entries, settings, Math.Max(declared, need.Plain))
        {
            Layout = [new CatalogLayout(0, own, 0), new CatalogLayout(1, pages, count)],
            InPlace = true,
            Interleaved = true,
        };
        var assembly = new CatalogAssembly(built, merges);
        CatalogSource[] sources =
        [
            new(0, 0, IsBase: true, document, catalog, own, 0, InPlace: true),
            new(1, 1, IsBase: false, source, source.Catalog ?? new PdfDictionary(0), pages, count, part.Title, PdfAssembler.Placement(part), Origin: 1),
        ];

        assembly.Analyze(sources[0]);
        assembly.Analyze(sources[1]);

        var attachments = Array.Find(merges, static merge => merge is AttachmentsMerge) as AttachmentsMerge;
        var index = new Dictionary<ObjectKey, PdfObjectId>(SeededComparer.Instance);
        var profiles = new ProfileDecoding();
        var buffer = ArrayPool<byte>.Shared.Rent(DocumentRewriter.CopyBufferLength);

        try
        {
            // The document: its pages and objects their own targets, only what the merges write of it written.
            var listed = document.Pages.Listed();
            var kept = new Dictionary<PdfObjectId, PdfObjectId>(count);
            var all = new HashSet<PdfObjectId>();

            for (var i = 0; i < count; i++)
            {
                if (listed[i].Id is { Number: > 0 } id)
                {
                    _ = kept.TryAdd(id, id);
                    _ = all.Add(id);
                }
            }

            using (var copier = new PdfObjectCopier(document, document.Reader, sink, false, kept, all, [], index) { InPlace = true, Profiles = profiles })
            {
                var first = new CatalogPart(sources[0], copier, buffer);
                assembly.Prepare(first);
                Settle(copier, buffer);

                foreach (var _ in assembly.Collect(first))
                {
                    Settle(copier, buffer);
                }

                Settle(copier, buffer);
                assembly.Release(first);
            }

            Copy(source, pages, count, node, sources[1], assembly, built, sink, output, entries, signatures, attachments, index, profiles, buffer);

            foreach (var _ in assembly.Write())
            {
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        // The document's catalog written again: its type, its tree, and its version where the pages need a later one.
        var written = built.Catalog;
        written.Set(PdfName.Type, PdfName.Catalog);
        written.Set(PdfName.Pages, catalog.GetRaw(PdfName.Pages)!);

        if (catalog.GetRaw(PdfName.Version) is { } version)
        {
            written.Set(PdfName.Version, version);
        }

        sink.WriteObject(catalogId, written, BalancedPageTree.OwnNumbers.Instance);
        return (need.Plain, need.PlainCause);
    }

    /// <summary>Copies the pages inserted, the second part, under node <paramref name="node"/> of the document's tree.</summary>
    private static void Copy(
        PdfDocument source,
        int[] pages,
        int count,
        PageList.Node node,
        CatalogSource inserted,
        CatalogAssembly assembly,
        CatalogOutput built,
        ChangeSetOutput sink,
        Pages output,
        List<PdfOperationEntry> entries,
        PartSignaturePolicy signatures,
        AttachmentsMerge? attachments,
        Dictionary<ObjectKey, PdfObjectId> index,
        ProfileDecoding profiles,
        byte[] buffer)
    {
        var list = source.Pages.Listed();
        var map = new Dictionary<PdfObjectId, PdfObjectId>();
        var all = new HashSet<PdfObjectId>();
        var structural = new HashSet<PdfObjectId>();

        for (var i = 0; i < pages.Length; i++)
        {
            if (list[pages[i]].Id is { Number: > 0 } id)
            {
                _ = map.TryAdd(id, output.Page(count + i));
            }
        }

        for (var i = 0; i < list.Count; i++)
        {
            // A kid that is no page — a missing object, a font a damaged tree names — is not one a reference must avoid.
            if (list[i].Id.Number > 0 && !source.Pages[(PdfPageIndex)i].IsStandIn)
            {
                _ = all.Add(list[i].Id);
            }
        }

        for (var i = 0; i < list.NodeCount; i++)
        {
            _ = structural.Add(list.NodeAt(i).Id);
        }

        if (source.Trailer.GetRaw(PdfName.Root) is PdfReference root)
        {
            _ = structural.Add(root.Id);
        }

        using var copier = new PdfObjectCopier(source, source.Reader, sink, false, map, all, structural, index)
        {
            Profiles = profiles,
            Shadowed = (node.CropBox >= 0, node.Rotate >= 0),
        };

        if (built.Settings.Prunes(pages.Length, list.Count))
        {
            copier.Prune(entries, 1);
        }

        var associated = signatures.Prepare(1, copier, sink);
        var part = new CatalogPart(inserted, copier, buffer);
        assembly.Prepare(part);
        Settle(copier, buffer);

        for (var i = 0; i < pages.Length; i++)
        {
            var page = source.Pages[(PdfPageIndex)pages[i]];
            var written = count + i;
            var file = i == 0 ? associated : default;

            if (page.IsStandIn)
            {
                copier.WriteBlank(output.Page(written), node.Id, file);
                entries.Add(new PdfOperationEntry(
                    PdfOperationCode.BlankPageWritten,
                    string.Create(CultureInfo.InvariantCulture, $"Page {pages[i]} is a kid the page tree names that the file lacks, or that is no page: page {output.Position(written)} was written blank, of US Letter size."),
                    (PdfPageIndex)output.Position(written),
                    Part: 1));
            }
            else
            {
                // A link left out is reported on the page as the document lists it.
                copier.WritePage(output.Page(written), page, node.Id, output.Position(written), buffer, file);
            }

            Settle(copier, buffer);
        }

        copier.WritePopups(buffer);
        Settle(copier, buffer);

        var finishing = signatures.Finish(source, 1, 1, output.Position(count), built, buffer, attachments, flush: false, default);
        Debug.Assert(finishing.IsCompleted, "Nothing written into a change set waits.");
        finishing.GetAwaiter().GetResult();

        foreach (var _ in assembly.Collect(part))
        {
            Settle(copier, buffer);
        }

        Settle(copier, buffer);
        assembly.Release(part);
        PageAssemblyWriter.Report(entries, copier, 1);
    }

    /// <summary>Writes the streams the copy met: their data is not read, only held (<see cref="ChangeSetOutput"/>).</summary>
    private static void Settle(PdfObjectCopier copier, byte[] buffer)
    {
        var settling = copier.Settle(buffer, flush: false, default);
        Debug.Assert(settling.IsCompleted, "Nothing written into a change set waits.");
        settling.GetAwaiter().GetResult();
    }

    /// <summary>
    /// The pages of the document an insertion writes, as the merges see them: the document's own, then those inserted, which
    /// land at the index given.
    /// </summary>
    /// <param name="list">The document's pages.</param>
    /// <param name="inserted">The numbers of the pages inserted, in order.</param>
    /// <param name="index">Where the first page inserted goes.</param>
    internal sealed class Pages(PageList list, PdfObjectId[] inserted, int index) : IOutputPages
    {
        /// <inheritdoc/>
        public int Count => list.Count + inserted.Length;

        /// <inheritdoc/>
        public PdfObjectId Page(int written) => written < list.Count ? list[written].Id : inserted[written - list.Count];

        /// <inheritdoc/>
        public int Position(int written) =>
            written >= list.Count ? index + written - list.Count
            : written < index ? written
            : written + inserted.Length;

        /// <inheritdoc/>
        public PdfObjectId PageAt(int position) =>
            position < index ? list[position].Id
            : position < index + inserted.Length ? inserted[position - index]
            : list[position - inserted.Length].Id;
    }
}
