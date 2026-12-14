using System.Buffers;
using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Writes a new document made of pages copied from one or more documents (M06, slice 3): extraction, and the pages-only merge
/// the assembly service grows from.
/// </summary>
/// <remarks>
/// <para>
/// The numbers are reserved ahead — the catalog, then a balanced page tree over every page (<see cref="BalancedPageTree"/>),
/// then the pages in order —, so that a reference to a later page needs no second pass. Each part is then copied forward, a
/// page at a time, through a copier of its own (<see cref="PdfObjectCopier"/>): its page, then every object the page leads to
/// that no earlier page did. The copiers share one deduplication index, so that a resource equal to one written already —
/// a font program, an image, a color profile — is written once. Memory follows the heaviest page's closure, plus a number per
/// object copied, plus a key per object shared.
/// </para>
/// <para>
/// The catalog written names the page tree, and what the merges of the parts' catalogs carry (<see cref="CatalogAssembly"/>):
/// each part is analyzed before a page is copied, readied once its copier is built, and collected once its pages are copied,
/// its copier still open; the catalog is written last. A key no merge owns is left out and reported, under
/// <see cref="PdfOperationCode.CatalogEntryDropped"/>. The document information dictionary is the first part's.
/// </para>
/// </remarks>
internal static class PageAssemblyWriter
{
    /// <summary>The pages of one document to copy, in order, counted from 0, and the part's title, if it has one.</summary>
    internal readonly record struct Part(PdfDocument Document, int[] Pages, string? Title = null);

    /// <summary>Writes the pages of <paramref name="parts"/>, in order, as a new document into <paramref name="output"/>.</summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="output"/> does not write; <paramref name="options"/> ask for an incremental update, which a new document
    /// cannot be, or for object streams with a classic table; no page is named; or a part names a page twice.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">A part names a page its document does not have.</exception>
    /// <exception cref="ObjectDisposedException">A document was disposed.</exception>
    /// <exception cref="PdfEncryptedException">A document is encrypted.</exception>
    /// <exception cref="PdfWriteException">An object holds a value no file holds.</exception>
    /// <exception cref="PdfLimitExceededException">A read the copy made was cut by a guard.</exception>
    /// <exception cref="IOException">A source ended before a stream's data: the file changed since it was read.</exception>
    /// <exception cref="OperationCanceledException">The monitor's token was canceled.</exception>
    /// <exception cref="InvalidOperationException">Another operation runs on a document.</exception>
    /// <param name="parts">The parts, in order.</param>
    /// <param name="output">The stream the document is written to.</param>
    /// <param name="options">The save's options; the defaults where null.</param>
    /// <param name="monitor">The operation's progress and cancellation.</param>
    /// <param name="settings">The policies of the catalog's merges; the defaults where null.</param>
    /// <param name="merges">The merges of the catalog; the table's own (<see cref="CatalogAssembly.Table"/>) where null.</param>
    public static PdfSaveResult Write(
        IReadOnlyList<Part> parts,
        Stream output,
        PdfSaveOptions? options,
        OperationMonitor monitor,
        AssemblySettings? settings = null,
        CatalogMerge[]? merges = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        options ??= PdfSaveOptions.Default;

        if (!output.CanWrite)
        {
            throw new ArgumentException("The stream does not write.", nameof(output));
        }

        if (options.Mode == PdfSaveMode.Incremental)
        {
            throw new ArgumentException("PdfSaveOptions.Mode is Incremental: pages copied make a new document, which has no file to update.", nameof(options));
        }

        CrossReferencePlan.Check(options);
        var documents = new List<PdfDocument>();

        foreach (var part in parts)
        {
            part.Document.ThrowIfDisposed();

            if (!documents.Contains(part.Document))
            {
                documents.Add(part.Document);
            }
        }

        foreach (var document in documents)
        {
            document.ThrowIfBusy(PdfDocument.SaveOperation);

            if (document.IsEncrypted)
            {
                throw new PdfEncryptedException("A document is encrypted: copying its pages needs the file key to write its strings and streams back, which the library cannot use yet.");
            }
        }

        var started = 0;
        var walked = 0;

        try
        {
            foreach (var document in documents)
            {
                document.BeginOperation(PdfDocument.SaveOperation);
                var reader = document.Reader;
                reader.BeginOperation(monitor);
                started++;
                reader.Monitor.Check();
                reader.SettleIndex();
                reader.BeginWalk("save");
                walked++;
            }

            // The pages are named against the trees as the settled indexes give them.
            var total = 0;

            foreach (var part in parts)
            {
                Check(part, "indexes");
                total += part.Pages.Length;
            }

            if (total == 0)
            {
                throw new ArgumentException("No page is named: a document written needs one at least.", nameof(parts));
            }

            settings ??= AssemblySettings.Default;
            return WriteStarted(parts, output, options, total, settings, merges ?? CatalogAssembly.Table(settings));
        }
        finally
        {
            for (var i = started - 1; i >= 0; i--)
            {
                var reader = documents[i].Reader;

                // Only a walk begun is ended: one the index's settling stopped short of was never begun.
                if (i < walked)
                {
                    reader.EndWalk();
                }

                reader.EndOperation();
                documents[i].EndOperation();
            }
        }
    }

    /// <summary>Refuses a part that names a page its document does not have, or one page twice.</summary>
    private static void Check(Part part, string parameter)
    {
        var list = part.Document.Pages.Listed();
        var seen = new HashSet<int>(SeededComparer.Instance);
        var objects = new HashSet<PdfObjectId>();

        foreach (var index in part.Pages)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index, parameter);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, list.Count, parameter);

            if (!seen.Add(index))
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $"Page {index} is named twice: a page copied twice from one part would share its content with itself. Name the document in two parts instead."),
                    parameter);
            }

            // A tree that lists one page object twice gives it two indexes: copied once each, the two would share content.
            if (list[index].Id is { Number: > 0 } id && !objects.Add(id))
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $"Page {index} is a page object the tree lists twice, named already under another index: copied twice from one part, it would share its content with itself. Name the document in two parts instead."),
                    parameter);
            }
        }
    }

    private static PdfSaveResult WriteStarted(
        IReadOnlyList<Part> parts,
        Stream output,
        PdfSaveOptions options,
        int total,
        AssemblySettings settings,
        CatalogMerge[] merges)
    {
        var first = parts[0].Document;
        var monitor = first.Reader;
        var diagnostics = new PdfDiagnostics();
        var plan = CrossReferencePlan.For(first, first.Catalog ?? new PdfDictionary(0), options, diagnostics);
        var number = Version(parts, options, plan, diagnostics);
        var version = PdfVersionRequirements.Format(number);
        var entries = new List<PdfOperationEntry>();
        var several = parts.Count > 1;

        using var writer = new PdfWriter(
            output,
            version,
            Math.Max(2, monitor.Guard.Bound(PdfLimit.NestingDepth)),
            crossReferenceStream: plan.Stream,
            objectStreams: plan.ObjectStreams);
        var catalogId = writer.Reserve();
        var tree = BalancedPageTree.Reserve(writer, total);
        var built = new CatalogOutput(writer, plan.ObjectStreams, tree, entries, settings, number);
        built.Catalog.Set(PdfName.Type, PdfName.Catalog);
        built.Catalog.Set(PdfName.Pages, PdfObjectCopier.Own(tree.Root));

        var catalog = new CatalogAssembly(built, merges);
        var sources = new CatalogSource[parts.Count];
        var start = 0;

        for (var p = 0; p < parts.Count; p++)
        {
            var (document, pages, title) = parts[p];
            sources[p] = new CatalogSource(p, several ? p : null, p == 0, document, document.Catalog ?? new PdfDictionary(0), pages, start, title);
            start += pages.Length;
            catalog.Analyze(sources[p]);
        }

        var index = new Dictionary<ObjectKey, PdfObjectId>(SeededComparer.Instance);
        var buffer = ArrayPool<byte>.Shared.Rent(DocumentRewriter.CopyBufferLength);
        var infoId = default(PdfObjectId);

        try
        {
            monitor.Monitor.Start(PdfProgressStage.Writing, total);
            var written = 0;

            for (var p = 0; p < parts.Count; p++)
            {
                var (document, pages, _) = parts[p];
                var list = document.Pages.Listed();
                var map = new Dictionary<PdfObjectId, PdfObjectId>();
                var all = new HashSet<PdfObjectId>();
                var structural = new HashSet<PdfObjectId>();

                for (var i = 0; i < list.Count; i++)
                {
                    // A kid that is no page — a missing object, a font a damaged tree names — is not one a reference must avoid.
                    if (list[i].Id.Number > 0 && !document.Pages[(PdfPageIndex)i].IsStandIn)
                    {
                        _ = all.Add(list[i].Id);
                    }
                }

                for (var i = 0; i < list.NodeCount; i++)
                {
                    _ = structural.Add(list.NodeAt(i).Id);
                }

                if (document.Trailer.GetRaw(PdfName.Root) is PdfReference root)
                {
                    _ = structural.Add(root.Id);
                }

                for (var i = 0; i < pages.Length; i++)
                {
                    var id = list[pages[i]].Id;

                    if (id.Number > 0)
                    {
                        _ = map.TryAdd(id, tree.Page(written + i));
                    }
                }

                using var copier = new PdfObjectCopier(document, monitor, writer, plan.ObjectStreams, map, all, structural, index);
                var part = new CatalogPart(sources[p], copier, buffer);
                catalog.Prepare(part);

                // After the merges prepared the part, which map the objects a value must not lead the copy to — a structure
                // element, which an /Info that names one would otherwise copy with the tree above it.
                if (p == 0 && document.Info is { } info)
                {
                    infoId = copier.WriteDirect(info, buffer);
                }

                foreach (var source in pages)
                {
                    monitor.Monitor.Advance(written);
                    var page = document.Pages[(PdfPageIndex)source];
                    var target = tree.Page(written);

                    if (page.IsStandIn)
                    {
                        copier.WriteBlank(target, tree.ParentOf(written));
                        entries.Add(new PdfOperationEntry(
                            PdfOperationCode.BlankPageWritten,
                            string.Create(CultureInfo.InvariantCulture, $"Page {source} is a kid the page tree names that the file lacks, or that is no page: page {written} was written blank, of US Letter size."),
                            (PdfPageIndex)written,
                            null,
                            several ? p : null));
                    }
                    else
                    {
                        copier.WritePage(target, page, tree.ParentOf(written), buffer);
                    }

                    written++;
                }

                catalog.Collect(part);
                Report(entries, copier, several ? p : null);
            }

            tree.WriteNodes(writer, plan.ObjectStreams);
            writer.WriteObject(catalogId, catalog.Write(), BalancedPageTree.OwnNumbers.Instance, plan.ObjectStreams);
            monitor.Monitor.End(written);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        var trailer = new PdfDictionary(2);
        trailer.Set(PdfName.Root, new PdfReference(catalogId));

        if (infoId != default)
        {
            trailer.Set(PdfName.Info, new PdfReference(infoId));
        }

        var identifier = options.DocumentId;
        writer.Finish(trailer, identifier is null ? default : identifier.Permanent.Span, identifier is null ? default : identifier.Changing.Span);
        return new PdfSaveResult(writer.Position, version, PdfSaveMode.FullRewrite, writer.Count, diagnostics, plan) { Report = new PdfOperationReport(entries) };
    }

    /// <summary>
    /// Gives the version written: the highest any part needs — its own, and what the cross-reference plan asks —, or the
    /// caller's choice, raised to that where it is lower and reported so.
    /// </summary>
    private static int Version(IReadOnlyList<Part> parts, PdfSaveOptions options, CrossReferencePlan plan, PdfDiagnostics diagnostics)
    {
        var minimum = 10;
        var scratch = new PdfDiagnostics();

        foreach (var part in parts)
        {
            minimum = Math.Max(minimum, PdfVersionRequirements.Resolve(part.Document, null, plan.NeedsPdf15, scratch));
        }

        var target = options.Version switch
        {
            PdfOutputVersion.Pdf17 => 17,
            PdfOutputVersion.Pdf20 => 20,
            _ => minimum,
        };

        if (minimum <= target)
        {
            return target;
        }

        diagnostics.Add(
            PdfDiagnosticSeverity.Information,
            PdfDiagnosticCode.WriteVersionRaised,
            $"The version written was raised from {PdfVersionRequirements.Format(target)} to {PdfVersionRequirements.Format(minimum)}: a document whose pages were copied needs it.");
        return minimum;
    }

    /// <summary>Reports the pages of a part not copied that what was copied of it referred to.</summary>
    private static void Report(List<PdfOperationEntry> entries, PdfObjectCopier copier, int? part)
    {
        if (copier.DroppedPageReferences > 0)
        {
            entries.Add(new PdfOperationEntry(
                PdfOperationCode.PageReferenceDropped,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{copier.DroppedPageReferences} {(copier.DroppedPageReferences == 1 ? "page" : "pages")} not copied {(copier.DroppedPageReferences == 1 ? "was" : "were")} referred to: each reference was written as nothing."),
                null,
                null,
                part));
        }
    }
}
