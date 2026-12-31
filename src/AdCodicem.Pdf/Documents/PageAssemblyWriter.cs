using System.Buffers;
using System.Diagnostics;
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
/// a font program, an image, a color profile — is written once, unless the settings turn it off
/// (<see cref="AssemblySettings.Deduplicate"/>). Memory follows the heaviest page's closure, plus a number per object copied,
/// plus a key per object shared.
/// </para>
/// <para>
/// The catalog written names the page tree, and what the merges of the parts' catalogs carry (<see cref="CatalogAssembly"/>):
/// each part is analyzed before a page is copied, readied once its copier is built, and collected once its pages are copied,
/// its copier still open; the catalog is written last. A key no merge owns is left out and reported, under
/// <see cref="PdfOperationCode.CatalogEntryDropped"/>. The document information dictionary is the base's
/// (<see cref="AssemblySettings.BasePart"/>), and so are the cross-reference format and the version a save of it keeps: a
/// base other than the first part is taken once before the others are analyzed, for those.
/// </para>
/// <para>
/// No signature survives into the document written (<see cref="PartSignaturePolicy"/>): the parts' signatures are found
/// before the header is written, a part its policy refuses refused then, and every signature value left out of the copy.
/// </para>
/// </remarks>
internal static class PageAssemblyWriter
{
    private static readonly PdfName AFRelationship = PdfName.Get("AFRelationship");
    private static readonly PdfName CI = PdfName.Get("CI");
    private static readonly PdfName Unspecified = PdfName.Get("Unspecified");

    /// <summary>The pages of one document to copy, in order, counted from 0, and the part's title, if it has one.</summary>
    /// <param name="Document">The document, held open throughout; null where <paramref name="Open"/> opens it for each pass.</param>
    /// <param name="Pages">The pages, counted from 0, in the order they are written.</param>
    /// <param name="Title">The part's title, which groups what it gives under one heading; null for none.</param>
    /// <param name="Outline">Where the part's outline goes.</param>
    /// <param name="Open">
    /// Where the part's document is opened again for each pass — once for the merges' analysis, once for the copy —, and closed
    /// after it, so that one such part is open at a time; null where <paramref name="Document"/> is held throughout.
    /// </param>
    /// <param name="Origin">
    /// The first part whose document is this part's — the same file, stream or instance —, counted from 0; negative where
    /// the writer works it out, from the instance a part holds (<see cref="CatalogSource.Origin"/>).
    /// </param>
    internal readonly record struct Part(
        PdfDocument? Document,
        int[] Pages,
        string? Title = null,
        PdfOutlinePlacement Outline = PdfOutlinePlacement.Keep,
        PartOpener? Open = null,
        int Origin = -1)
    {
        /// <summary>Gives a part whose document <paramref name="open"/> opens again for each pass, the first part of that document being <paramref name="origin"/>.</summary>
        public static Part Reopened(PartOpener open, int[] pages, string? title, PdfOutlinePlacement outline, int origin) =>
            new() { Open = open, Pages = pages, Title = title, Outline = outline, Origin = origin };
    }

    /// <summary>A part's document opened again, and what closes it: the document, then the stream it reads.</summary>
    internal readonly record struct PartLease(PdfDocument Document, IDisposable Owner);

    /// <summary>Opens a part's document again, a new instance of the same file, unchanged since its analysis.</summary>
    internal delegate PartLease PartOpener();

    /// <summary>
    /// What the analysis of parts opened again found that the writer needs before its first byte: each part's signatures, its
    /// policy checked, and the version each needs.
    /// </summary>
    internal sealed record Prelude(PartSignatures[] Signatures, VersionNeed[] Versions);

    /// <summary>A part taken for a pass, and what closes it: null for a document held throughout.</summary>
    private readonly record struct Taken(PdfDocument Document, IDisposable? Owner = null);

    /// <summary>Writes the pages of <paramref name="parts"/>, in order, as a new document into <paramref name="output"/>.</summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="output"/> does not write; <paramref name="options"/> ask for an incremental update, which a new document
    /// cannot be, or for object streams with a classic table; no page is named; or a part names a page twice.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">A part names a page its document does not have.</exception>
    /// <exception cref="ObjectDisposedException">A document was disposed.</exception>
    /// <exception cref="PdfEncryptedException">A document is encrypted.</exception>
    /// <exception cref="PdfSignatureInvalidationException">
    /// A part is certified, or signed, and <paramref name="settings"/>' policy for it refuses it: nothing was written.
    /// </exception>
    /// <exception cref="PdfWriteException">An object holds a value no file holds.</exception>
    /// <exception cref="PdfLimitExceededException">A read the copy made was cut by a guard.</exception>
    /// <exception cref="IOException">A source ended before a stream's data: the file changed since it was read.</exception>
    /// <exception cref="OperationCanceledException">The monitor's token was canceled.</exception>
    /// <exception cref="InvalidOperationException">Another operation runs on a document.</exception>
    /// <param name="parts">The parts, in order.</param>
    /// <param name="output">The stream the document is written to.</param>
    /// <param name="options">The save's options; the defaults where null.</param>
    /// <param name="monitor">The operation's progress and cancellation.</param>
    /// <param name="settings">The policies of the catalog's merges and of the parts' signatures; the defaults where null.</param>
    /// <param name="merges">The merges of the catalog; the table's own (<see cref="CatalogAssembly.Table"/>) where null.</param>
    /// <param name="prelude">
    /// What the analysis of the parts found, for parts opened again for each pass; found here, where null, from the documents
    /// held, every part's.
    /// </param>
    /// <param name="places">
    /// The place in the document written of each page, by its rank among the pages the parts give; null or empty where they follow one
    /// another.
    /// </param>
    public static PdfSaveResult Write(
        IReadOnlyList<Part> parts,
        Stream output,
        PdfSaveOptions? options,
        OperationMonitor monitor,
        AssemblySettings? settings = null,
        CatalogMerge[]? merges = null,
        Prelude? prelude = null,
        int[]? places = null)
    {
        var task = Run(parts, output, options, monitor, settings, prelude, places ?? [], async: false, default, merges);

        // A synchronous write awaits nothing: its task is complete, its result or its exception there to take.
        Debug.Assert(task.IsCompleted, "A synchronous write awaits nothing.");
        return task.GetAwaiter().GetResult();
    }

    /// <summary>
    /// Writes the pages of <paramref name="parts"/> as <see cref="Write"/> does, the same bytes, giving them to
    /// <paramref name="output"/> through its asynchronous writes: between pages, and between the pieces of a stream's data.
    /// </summary>
    /// <param name="parts">The parts, in order.</param>
    /// <param name="output">The stream the document is written to.</param>
    /// <param name="options">The save's options; the defaults where null.</param>
    /// <param name="monitor">The operation's progress and cancellation.</param>
    /// <param name="settings">The policies of the catalog's merges and of the parts' signatures; the defaults where null.</param>
    /// <param name="prelude">What the analysis of the parts found, as <see cref="Write"/> takes it.</param>
    /// <param name="places">The place of each page, as <see cref="Write"/> takes it.</param>
    /// <param name="cancellationToken">Given to the stream's writes.</param>
    /// <returns>The task of the write; it fails as <see cref="Write"/> throws.</returns>
    public static ValueTask<PdfSaveResult> WriteAsync(
        IReadOnlyList<Part> parts,
        Stream output,
        PdfSaveOptions? options,
        OperationMonitor monitor,
        AssemblySettings? settings,
        Prelude? prelude,
        int[] places,
        CancellationToken cancellationToken) =>
        Run(parts, output, options, monitor, settings, prelude, places, async: true, cancellationToken);

    private static async ValueTask<PdfSaveResult> Run(
        IReadOnlyList<Part> parts,
        Stream output,
        PdfSaveOptions? options,
        OperationMonitor monitor,
        AssemblySettings? settings,
        Prelude? prelude,
        int[] places,
        bool async,
        CancellationToken cancellationToken,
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
        var held = new List<PdfDocument>();
        var total = 0;

        foreach (var part in parts)
        {
            total += part.Pages.Length;

            if (part.Document is { } document)
            {
                document.ThrowIfDisposed();

                if (!held.Contains(document))
                {
                    held.Add(document);
                }
            }
        }

        // The portfolios whose files are attached are read once the parts are copied, held like the parts' documents.
        PdfDocument? portfolio = null;

        foreach (var file in settings?.Unpacking?.Files ?? [])
        {
            // The files of one portfolio follow one another.
            if (!ReferenceEquals(file.Document, portfolio))
            {
                portfolio = file.Document;
                portfolio.ThrowIfDisposed();

                if (!held.Contains(portfolio))
                {
                    held.Add(portfolio);
                }
            }
        }

        foreach (var document in held)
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
            foreach (var document in held)
            {
                Begin(document, monitor, ref started, ref walked);
            }

            // The pages a document held throughout names are checked against its tree as the settled index gives it.
            foreach (var part in parts)
            {
                if (part.Document is not null)
                {
                    Check(part.Document, part.Pages, "indexes", imposed: settings?.Sheets is not null);
                }
            }

            if (total == 0)
            {
                throw new ArgumentException("No page is named: a document written needs one at least.", nameof(parts));
            }

            settings ??= AssemblySettings.Default;

            // A part its policy refuses is refused before the header, the first bytes written: here, or in the plan that
            // found the signatures of parts opened again.
            if (prelude is null)
            {
                prelude = new Prelude(new PartSignatures[parts.Count], new VersionNeed[parts.Count]);

                for (var p = 0; p < parts.Count; p++)
                {
                    var document = parts[p].Document ?? throw new ArgumentException("A part opened again needs its prelude, found when it was analyzed.", nameof(prelude));
                    prelude.Versions[p] = VersionNeed.Of(document);
                }

                var checkedPolicy = PartSignaturePolicy.Check(parts, settings);

                // The search read every page's annotations: the copy starts a walk of its own, as after a part's inspection,
                // and is not left what remains of the budget the search spent. One the search's reads were cut in is refused.
                foreach (var document in held)
                {
                    var reader = document.Reader;
                    DocumentRewriter.ThrowIfCut(reader, reader.WalkCutsAtBegin);
                    reader.EndWalk();
                    reader.BeginWalk("save");
                }

                return await WriteStarted(parts, output, options, total, settings, merges ?? CatalogAssembly.Table(settings), checkedPolicy, prelude, places, monitor, async, cancellationToken)
                    .ConfigureAwait(false);
            }

            var signatures = PartSignaturePolicy.Of(parts, prelude.Signatures, settings);
            return await WriteStarted(parts, output, options, total, settings, merges ?? CatalogAssembly.Table(settings), signatures, prelude, places, monitor, async, cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            End(held, started, walked);
        }
    }

    /// <summary>
    /// Finds what the writer needs of the document of the pages <paramref name="taken"/> before its first byte — its signatures, unless
    /// an earlier part of the document found them (<paramref name="form"/>), and those of its <paramref name="pages"/>, through
    /// what the search of the document reads (<paramref name="reads"/>), its policy checked, and the version it needs, unless found before (<paramref name="version"/>) —, under
    /// an operation and a walk of their own.
    /// </summary>
    /// <exception cref="PdfSignatureInvalidationException">The part is certified, or signed, and its policy refuses it.</exception>
    public static (PartSignatures Signatures, VersionNeed Version) Inspect(
        PdfDocument document, int[] pages, PartSignatures.Reads reads, PagesTaken taken, AssemblySettings settings, OperationMonitor monitor, PartSignatures? form = null, VersionNeed? version = null)
    {
        var started = 0;
        var walked = 0;
        List<PdfDocument> documents = [document];

        try
        {
            Begin(document, monitor.WithoutProgress(), ref started, ref walked);
            var inspected = (PartSignaturePolicy.Find(document, pages, reads, taken, settings, form), version ?? VersionNeed.Of(document));

            // A part opened again for each pass does not take its version need again: one a cut read lowered is refused here.
            DocumentRewriter.ThrowIfCut(document.Reader, document.Reader.WalkCutsAtBegin);
            return inspected;
        }
        finally
        {
            End(documents, started, walked);
        }
    }

    /// <summary>
    /// Settles the index of <paramref name="document"/> under the operation's token, as a save does before it reads: what is
    /// listed before a rebuild a later read sets off may lack pages or files the file holds.
    /// </summary>
    internal static void Settle(PdfDocument document, OperationMonitor monitor)
    {
        var (started, walked) = (0, 0);

        try
        {
            Begin(document, monitor.WithoutProgress(), ref started, ref walked);
        }
        finally
        {
            End([document], started, walked);
        }
    }

    /// <summary>Begins the save's operation and walk on <paramref name="document"/>, its index settled, counting what began.</summary>
    internal static void Begin(PdfDocument document, OperationMonitor monitor, ref int started, ref int walked)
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

    /// <summary>Ends what <see cref="Begin"/> began on the first <paramref name="started"/> of <paramref name="documents"/>, last first.</summary>
    internal static void End(List<PdfDocument> documents, int started, int walked)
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

    /// <summary>
    /// Refuses pages that name a page <paramref name="document"/> does not have, or one page twice; <paramref name="imposed"/>, a page
    /// object the tree lists twice is drawn twice.
    /// </summary>
    internal static void Check(PdfDocument document, int[] pages, string parameter, bool imposed = false)
    {
        var list = document.Pages.Listed();
        var seen = new HashSet<int>(SeededComparer.Instance);
        var objects = new HashSet<PdfObjectId>();

        foreach (var index in pages)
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
            if (!imposed && list[index].Id is { Number: > 0 } id && !objects.Add(id))
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $"Page {index} is a page object the tree lists twice, named already under another index: copied twice from one part, it would share its content with itself. Name the document in two parts instead."),
                    parameter);
            }
        }
    }

    /// <summary>
    /// Opens part <paramref name="part"/>'s document where it is opened again for each pass, its operation and walk begun, or
    /// gives the one held throughout, begun already.
    /// </summary>
    private static Taken Take(Part part, OperationMonitor monitor)
    {
        if (part.Document is { } held)
        {
            return new Taken(held);
        }

        var lease = part.Open!();
        var document = lease.Document;
        var started = 0;
        var walked = 0;

        try
        {
            document.ThrowIfDisposed();

            if (document.IsEncrypted)
            {
                throw new PdfEncryptedException("A document is encrypted: copying its pages needs the file key to write its strings and streams back, which the library cannot use yet.");
            }

            Begin(document, monitor, ref started, ref walked);

            // The pages are checked against the tree as this instance's settled index gives it.
            Check(document, part.Pages, "indexes");
            return new Taken(document, lease.Owner);
        }
        catch
        {
            try
            {
                End([document], started, walked);
            }
            finally
            {
                lease.Owner.Dispose();
            }

            throw;
        }
    }

    /// <summary>
    /// The refusal of a part opened again for its copy that no longer holds what its analysis read: only an assembly opens
    /// a part again, and the caller of its write passes the plan, whose parts must be unchanged since it was made.
    /// </summary>
    /// <param name="what">What the part lost, in words.</param>
    /// <param name="plan">The name of the parameter the refusal names, the plan of its write.</param>
    internal static ArgumentException Changed(string what, string plan = "plan") => new($"A part changed since it was analyzed: {what}.", plan);

    /// <summary>
    /// Lets go of the document of part <paramref name="p"/> once it is closed, so that the parts written hold no memory of
    /// the parts before them: nothing reads its source again until the part is opened again, which gives it its new
    /// instance.
    /// </summary>
    private static void Forget(CatalogSource[] sources, int p, bool reopened)
    {
        if (reopened)
        {
            sources[p] = sources[p] with { Document = null!, Catalog = new PdfDictionary(0) };
        }
    }

    /// <summary>
    /// Gives each part its place in the output and the first part of its document — the one the caller named, or else the
    /// first that holds the same instance —, so that the merges read a document given as several parts once.
    /// </summary>
    private static CatalogLayout[] Layout(IReadOnlyList<Part> parts)
    {
        var layout = new CatalogLayout[parts.Count];
        var held = new Dictionary<PdfDocument, int>(ReferenceEqualityComparer.Instance);
        var start = 0;

        for (var p = 0; p < parts.Count; p++)
        {
            var part = parts[p];
            var origin = part.Origin >= 0 ? part.Origin : part.Document is { } document ? held.TryAdd(document, p) ? p : held[document] : p;
            layout[p] = new CatalogLayout(origin, part.Pages, start);
            start += part.Pages.Length;
        }

        return layout;
    }

    /// <summary>
    /// Gives the pages of part <paramref name="p"/>'s document that any of its parts copies, each to its first copy, so that
    /// a reference from one part to a page another copies lands there: null for a document given once. Built at the
    /// document's first part, the numbers the same in every instance of it, and let go of at its last.
    /// </summary>
    private static Dictionary<PdfObjectId, PdfObjectId>? Elsewhere(
        CatalogLayout[] layout,
        int[] next,
        int p,
        PageList list,
        BalancedPageTree tree,
        Dictionary<int, Dictionary<PdfObjectId, PdfObjectId>> shared)
    {
        var origin = layout[p].Origin;

        if (next[origin] < 0)
        {
            return null;
        }

        if (!shared.TryGetValue(origin, out var pages))
        {
            pages = [];

            for (var q = origin; q >= 0; q = next[q])
            {
                var (_, given, first) = layout[q];

                for (var i = 0; i < given.Length; i++)
                {
                    // DestinationsMerge, which every assembly runs, refused a part naming a page the first part's opening
                    // lacks before any copy.
                    if (list[given[i]].Id is { Number: > 0 } id)
                    {
                        _ = pages.TryAdd(id, tree.Page(first + i));
                    }
                }
            }

            shared.Add(origin, pages);
        }

        // The document's last part lets the pages go.
        if (next[p] < 0)
        {
            _ = shared.Remove(origin);
        }

        return pages;
    }

    /// <summary>
    /// Gives the pages of part <paramref name="p"/>'s document, which the copy refuses to follow into, and its page tree's
    /// nodes and catalog, which it never copies. A document given as several parts has them built at its first part, the
    /// numbers the same in every instance of it, shared by the others and let go of at its last (#977), so that a part costs
    /// its own pages rather than its document's.
    /// </summary>
    private static (HashSet<PdfObjectId> All, HashSet<PdfObjectId> Structural) Sets(
        CatalogLayout[] layout,
        int[] next,
        int p,
        PdfDocument document,
        PageList list,
        Dictionary<int, (HashSet<PdfObjectId> All, HashSet<PdfObjectId> Structural)> sets)
    {
        var origin = layout[p].Origin;

        if (!sets.TryGetValue(origin, out var built))
        {
            built = Sets(document, list);

            // Kept only while a later part of the document is still to copy.
            if (next[p] >= 0)
            {
                sets.Add(origin, built);
            }
        }
        else if (next[p] < 0)
        {
            _ = sets.Remove(origin);
        }

        return built;
    }

    /// <summary>Gives the pages of <paramref name="document"/>, and its page tree's nodes and catalog.</summary>
    internal static (HashSet<PdfObjectId> All, HashSet<PdfObjectId> Structural) Sets(PdfDocument document, PageList list)
    {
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

        return (all, structural);
    }

    /// <summary>
    /// Copies the files an unpacking attaches to the volume (<see cref="UnpackSettings.Files"/>), each file specification without
    /// its values in the portfolio, and with the relationship <c>Unspecified</c> where it gives none.
    /// </summary>
    private static async ValueTask Attach(
        CatalogOutput built,
        AttachmentsMerge? attachments,
        PdfWriter writer,
        bool objectStreams,
        Dictionary<ObjectKey, PdfObjectId> index,
        byte[] buffer,
        bool async,
        CancellationToken cancellationToken)
    {
        var files = built.Settings.Unpacking?.Files ?? [];

        // The files of one portfolio follow one another: its pages are listed once.
        for (var i = 0; i < files.Count;)
        {
            var document = files[i].Document;
            var (all, structural) = Sets(document, document.Pages.Listed());
            using var copier = new PdfObjectCopier(document, document.Reader, writer, objectStreams, [], all, structural, index)
            {
                Deduplicate = built.Settings.Deduplicate,
            };

            for (; i < files.Count && ReferenceEquals(files[i].Document, document); i++)
            {
                document.Reader.Monitor.Check();
                var specification = files[i].Attachment.FileSpecification.Clone();
                _ = specification.Remove(CI);

                if (!specification.ContainsKey(AFRelationship))
                {
                    specification.Set(AFRelationship, Unspecified);
                }

                attachments!.Associate(PdfString.FromText(files[i].Name), copier.WriteDirect(specification, buffer));
                await copier.Settle(buffer, async, cancellationToken).ConfigureAwait(false);
            }

            DocumentRewriter.ThrowIfCut(document.Reader, document.Reader.WalkCutsAtBegin);
            Report(built.Entries, copier);
        }
    }

    /// <summary>Gives, for each part, the next part of its document, counted from 0; negative for the last.</summary>
    private static int[] Next(CatalogLayout[] layout)
    {
        var next = new int[layout.Length];
        var after = new Dictionary<int, int>(SeededComparer.Instance);

        for (var p = layout.Length - 1; p >= 0; p--)
        {
            next[p] = after.TryGetValue(layout[p].Origin, out var q) ? q : -1;
            after[layout[p].Origin] = p;
        }

        return next;
    }

    /// <summary>Ends and closes what <see cref="Take"/> opened: nothing for a document held throughout.</summary>
    private static void Release(Taken taken)
    {
        if (taken.Owner is { } owner)
        {
            try
            {
                End([taken.Document], 1, 1);
            }
            finally
            {
                owner.Dispose();
            }
        }
    }

    private static async ValueTask<PdfSaveResult> WriteStarted(
        IReadOnlyList<Part> parts,
        Stream output,
        PdfSaveOptions options,
        int total,
        AssemblySettings settings,
        CatalogMerge[] merges,
        PartSignaturePolicy signatures,
        Prelude prelude,
        int[] places,
        OperationMonitor monitor,
        bool async,
        CancellationToken cancellationToken)
    {
        var diagnostics = new PdfDiagnostics();
        var entries = new List<PdfOperationEntry>();
        var several = parts.Count > 1;
        var sources = new CatalogSource[parts.Count];
        PdfWriter? writer = null;
        CatalogOutput? built = null;
        CatalogAssembly? catalog = null;
        BalancedPageTree? tree = null;
        CrossReferencePlan plan = default;
        var catalogId = default(PdfObjectId);
        var version = string.Empty;
        var start = 0;
        var layout = Layout(parts);
        var basePart = settings.BasePart;

        try
        {
            // A base other than the first part decides what the file is written as before any part is analyzed: it is taken
            // once more for that.
            if (basePart != 0)
            {
                var taken = Take(parts[basePart], monitor);

                try
                {
                    Begin(taken.Document);
                }
                finally
                {
                    Release(taken);
                }
            }

            // Analysis: each part taken in turn — a part opened again for each pass closed once every merge analyzed it.
            for (var p = 0; p < parts.Count; p++)
            {
                var taken = Take(parts[p], monitor);

                try
                {
                    var document = taken.Document;

                    if (p == 0 && basePart == 0)
                    {
                        Begin(document);
                    }

                    var (_, pages, title, outline, open, _) = parts[p];
                    sources[p] = new CatalogSource(p, several ? p : null, p == basePart, document, document.Catalog ?? new PdfDictionary(0), pages, start, title, outline, open is not null, layout[p].Origin);
                    start += pages.Length;
                    catalog!.Analyze(sources[p]);
                }
                finally
                {
                    Release(taken);
                    Forget(sources, p, parts[p].Open is not null);
                }
            }

            return await Copy(parts, options, writer!, built!, catalog!, tree!, plan, catalogId, version, total, sources, signatures, merges, entries, diagnostics, monitor, async, cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            writer?.Dispose();
        }

        // Starts the output from the base's document: the cross-reference plan and the version it keeps, the writer, the
        // catalog's merges.
        void Begin(PdfDocument document)
        {
            plan = CrossReferencePlan.For(document, document.Catalog ?? new PdfDictionary(0), options, diagnostics);
            var number = Version(prelude.Versions, basePart, options, plan, diagnostics, settings.Outline);
            version = PdfVersionRequirements.Format(number);
            writer = new PdfWriter(
                output,
                version,
                Math.Max(2, document.Reader.Guard.Bound(PdfLimit.NestingDepth)),
                deferred: async,
                crossReferenceStream: plan.Stream,
                objectStreams: plan.ObjectStreams);
            catalogId = writer.Reserve();
            tree = BalancedPageTree.Reserve(writer, settings.Sheets?.Sheets.Count ?? total, places);
            IOutputPages written = settings.Sheets is { } sheets ? new SheetPages(tree, sheets) : tree;
            built = new CatalogOutput(writer, plan.ObjectStreams, written, entries, settings, number) { Layout = layout, Interleaved = places.Length > 0, Diagnostics = diagnostics };
            built.Catalog.Set(PdfName.Type, PdfName.Catalog);
            built.Catalog.Set(PdfName.Pages, PdfObjectCopier.Own(tree.Root));
            catalog = new CatalogAssembly(built, merges);
        }
    }

    /// <summary>
    /// Copies each part's pages, a part taken at a time, then writes the page tree, the catalog and the trailer. The data of
    /// the streams met is written at fixed points — after the merges prepared a part, after each page, at each step the
    /// merges take as they collect and complete the part's catalog (<see cref="CatalogAssembly.Collect"/>) —, the same in a
    /// synchronous write and an asynchronous one, so that both write the same bytes; asynchronous, the buffer is given to
    /// the stream there, and between the page tree's nodes and the merges' writing of the output's catalog.
    /// </summary>
    private static async ValueTask<PdfSaveResult> Copy(
        IReadOnlyList<Part> parts,
        PdfSaveOptions options,
        PdfWriter writer,
        CatalogOutput built,
        CatalogAssembly catalog,
        BalancedPageTree tree,
        CrossReferencePlan plan,
        PdfObjectId catalogId,
        string version,
        int total,
        CatalogSource[] sources,
        PartSignaturePolicy signatures,
        CatalogMerge[] merges,
        List<PdfOperationEntry> entries,
        PdfDiagnostics diagnostics,
        OperationMonitor monitor,
        bool async,
        CancellationToken cancellationToken)
    {
        var several = parts.Count > 1;

        // The parts' originals, where they are attached, are listed in the embedded files' tree that merge writes.
        var attachments = Array.Find(merges, static merge => merge is AttachmentsMerge) as AttachmentsMerge;
        var index = new Dictionary<ObjectKey, PdfObjectId>(SeededComparer.Instance);
        var profiles = new ProfileDecoding();
        var buffer = ArrayPool<byte>.Shared.Rent(DocumentRewriter.CopyBufferLength);
        var infoId = default(PdfObjectId);
        var progress = monitor;

        // The pages of each document given as several parts, the parts' copies of them, while a part of it is still to copy.
        var shared = new Dictionary<int, Dictionary<PdfObjectId, PdfObjectId>>(SeededComparer.Instance);
        var sets = new Dictionary<int, (HashSet<PdfObjectId> All, HashSet<PdfObjectId> Structural)>(SeededComparer.Instance);
        var next = Next(built.Layout);

        try
        {
            progress.Start(PdfProgressStage.Writing, total);
            var written = 0;

            for (var p = 0; p < parts.Count; p++)
            {
                var taken = Take(parts[p], monitor);

                try
                {
                    var document = taken.Document;
                    var pages = parts[p].Pages;
                    sources[p] = sources[p] with { Document = document, Catalog = document.Catalog ?? new PdfDictionary(0) };
                    var list = document.Pages.Listed();
                    var map = new Dictionary<PdfObjectId, PdfObjectId>();
                    var (all, structural) = built.Settings.Reads?.Sets ?? Sets(built.Layout, next, p, document, list, sets);

                    if (built.Settings.Reads is { } reads)
                    {
                        reads.Sets = (all, structural);
                    }

                    for (var i = 0; i < pages.Length; i++)
                    {
                        var id = list[pages[i]].Id;

                        if (id.Number > 0)
                        {
                            _ = map.TryAdd(id, built.Tree.Page(written + i));
                        }
                    }

                    using var copier = new PdfObjectCopier(document, document.Reader, writer, plan.ObjectStreams, map, all, structural, index)
                    {
                        Elsewhere = Elsewhere(built.Layout, next, p, list, tree, shared),
                        Profiles = profiles,
                        Deduplicate = built.Settings.Deduplicate,
                    };

                    if (built.Settings.Prunes(pages.Length, list.Count))
                    {
                        copier.Prune(entries, several ? p : null, built.Settings.Reads);
                    }

                    var associated = signatures.Prepare(p, copier, writer);
                    var firstPage = written;
                    var part = new CatalogPart(sources[p], copier, buffer);
                    catalog.Prepare(part);

                    // After the merges prepared the part, which map the objects a value must not lead the copy to — a structure
                    // element, which an /Info that names one would otherwise copy with the tree above it —, and settled the
                    // dictionary the output is written with: the base's, the caller's, or one of them settled with the packet.
                    if (p == built.Settings.BasePart && built.Information is { } info)
                    {
                        infoId = copier.WriteDirect(info, buffer);
                        built.Information = null;
                    }

                    await copier.Settle(buffer, async, cancellationToken).ConfigureAwait(false);

                    if (built.Settings.Sheets is { } sheets)
                    {
                        var laid = new SheetWriter(copier, document.Reader.Guard, entries, sheets, document.Annotations);

                        for (var s = 0; s < sheets.Sheets.Count; s++)
                        {
                            foreach (var cell in sheets.Sheets[s].Cells)
                            {
                                if (cell is PdfImposedPage placed)
                                {
                                    progress.Advance(written++);
                                    laid.Lay(placed, document.Pages[placed.Page], buffer);
                                    await copier.Settle(buffer, async, cancellationToken).ConfigureAwait(false);
                                }
                            }

                            laid.Finish(sheets.Sheets[s].Size, tree.PageAt(s), tree.ParentOf(s), buffer);
                            await copier.Settle(buffer, async, cancellationToken).ConfigureAwait(false);
                        }

                        pages = [];
                    }

                    foreach (var source in pages)
                    {
                        progress.Advance(written);
                        var page = document.Pages[(PdfPageIndex)source];
                        var target = tree.Page(written);

                        // The part's original, where it is attached, is an associated file of the part's first page.
                        var file = written == firstPage ? associated : default;

                        if (page.IsStandIn)
                        {
                            copier.WriteBlank(target, tree.ParentOf(written), file);
                            entries.Add(new PdfOperationEntry(
                                PdfOperationCode.BlankPageWritten,
                                string.Create(CultureInfo.InvariantCulture, $"Page {source} is a kid the page tree names that the file lacks, or that is no page: page {tree.Position(written)} was written blank, of US Letter size."),
                                (PdfPageIndex)tree.Position(written),
                                Part: several ? p : null));
                        }
                        else
                        {
                            copier.WritePage(target, page, tree.ParentOf(written), tree.Position(written), buffer, file);
                        }

                        written++;
                        await copier.Settle(buffer, async, cancellationToken).ConfigureAwait(false);
                    }

                    copier.WritePopups(buffer);
                    await copier.Settle(buffer, async, cancellationToken).ConfigureAwait(false);
                    await signatures.Finish(document, p, several ? p : null, built.Tree.Position(firstPage), built, buffer, attachments, async, cancellationToken).ConfigureAwait(false);
                    // The merges write a part's catalog — its structure most, an element a step — between flushes, so that a writer
                    // that is deferred holds no more than a piece of it.
                    foreach (var _ in catalog.Collect(part))
                    {
                        await copier.Settle(buffer, async, cancellationToken).ConfigureAwait(false);
                    }

                    await copier.Settle(buffer, async, cancellationToken).ConfigureAwait(false);

                    // The streams settled, the copier has written its last object: the merges let go of the part.
                    catalog.Release(part);
                    Report(entries, copier, several ? p : null);
                }
                finally
                {
                    Release(taken);
                    Forget(sources, p, parts[p].Open is not null);
                }
            }

            await Attach(built, attachments, writer, plan.ObjectStreams, index, buffer, async, cancellationToken).ConfigureAwait(false);

            foreach (var _ in tree.Nodes(writer, plan.ObjectStreams))
            {
                await Flush(writer, async, cancellationToken).ConfigureAwait(false);
            }

            foreach (var _ in catalog.Write())
            {
                await Flush(writer, async, cancellationToken).ConfigureAwait(false);
            }

            // A dictionary a merge held until every part was written, and wrote itself (MetadataMerge, under a PDF/A-4 claim).
            if (built.InformationId != default)
            {
                infoId = built.InformationId;
            }

            writer.WriteObject(catalogId, built.Catalog, BalancedPageTree.OwnNumbers.Instance, plan.ObjectStreams);
            built.Settings.Reads?.CountData(profiles.BytesTaken);
            progress.End(written);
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

        if (async)
        {
            await writer.FinishAsync(trailer, identifier?.Permanent ?? default, identifier?.Changing ?? default, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            writer.Finish(trailer, identifier is null ? default : identifier.Permanent.Span, identifier is null ? default : identifier.Changing.Span);
        }

        return new PdfSaveResult(writer.Position, version, PdfSaveMode.FullRewrite, writer.Count, diagnostics, plan) { Report = new PdfOperationReport(entries) };
    }

    /// <summary>Gives the stream what a deferred writer holds, once it holds a buffer's worth; nothing for a writer that is not.</summary>
    private static ValueTask Flush(PdfWriter writer, bool async, CancellationToken cancellationToken) =>
        async ? writer.FlushAsync(cancellationToken) : ValueTask.CompletedTask;

    /// <summary>
    /// Gives the version written (ADR 40): the caller's choice, or else what the base, part <paramref name="basePart"/>, needs,
    /// raised to the highest any part needs — the version it declares, its developer extensions, what the cross-reference plan
    /// asks — or <paramref name="outline"/>, the caller's, does where that is later, and the raise reported, naming the part and
    /// what needs it.
    /// </summary>
    private static int Version(VersionNeed[] needs, int basePart, PdfSaveOptions options, CrossReferencePlan plan, PdfDiagnostics diagnostics, PdfOutline? outline = null)
    {
        var minimum = 10;
        var needing = 0;
        var cause = string.Empty;
        var baseNeeds = 0;

        for (var p = 0; p < needs.Length; p++)
        {
            var (version, why) = needs[p].Under(plan.NeedsPdf15);

            if (p == basePart)
            {
                baseNeeds = version;
            }

            if (version > minimum)
            {
                (minimum, needing, cause) = (version, p, why);
            }
        }

        if (outline is not null && OutlineLayout.Needs(outline) is var given && given.Version > minimum)
        {
            (minimum, needing, cause) = (given.Version, -1, given.Cause);
        }

        var target = options.Version switch
        {
            PdfOutputVersion.Pdf17 => 17,
            PdfOutputVersion.Pdf20 => 20,
            _ => baseNeeds,
        };

        if (minimum <= target)
        {
            return target;
        }

        var where = needs.Length > 1 && needing >= 0 ? string.Create(CultureInfo.InvariantCulture, $"in part {needing}, ") : string.Empty;
        diagnostics.Add(
            PdfDiagnosticSeverity.Information,
            PdfDiagnosticCode.WriteVersionRaised,
            $"The version written was raised from {PdfVersionRequirements.Format(target)} to {PdfVersionRequirements.Format(minimum)}: {where}{cause} needs it.");
        return minimum;
    }

    /// <summary>Reports the pages of a part not copied that what was copied of it referred to.</summary>
    internal static void Report(List<PdfOperationEntry> entries, PdfObjectCopier copier, int? part = null)
    {
        if (copier.DroppedPageReferences > 0)
        {
            entries.Add(new PdfOperationEntry(
                PdfOperationCode.PageReferenceDropped,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{copier.DroppedPageReferences} {(copier.DroppedPageReferences == 1 ? "page" : "pages")} not copied {(copier.DroppedPageReferences == 1 ? "was" : "were")} referred to: each reference was written as nothing."),
                Part: part));
        }

        foreach (var field in copier.SignaturesLeftOut)
        {
            entries.Add(new PdfOperationEntry(
                PdfOperationCode.SignatureNotCarried,
                $"{(field is { } id ? $"The signature field {id}" : "A signature field written direct")}, which is not of the form, held a signature, which the copy leaves out.",
                ObjectId: field,
                Part: part));
        }
    }
}
