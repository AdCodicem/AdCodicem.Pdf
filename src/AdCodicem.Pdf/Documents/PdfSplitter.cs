using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Makes several documents of one under the options it was built with (M07, ADR 68): <see cref="Analyze"/> finds the parts,
/// <see cref="Write"/> writes them one at a time and reports what each lost.
/// </summary>
/// <remarks>
/// A splitter holds no state beyond its options, so one instance serves any number of threads and can be registered as a
/// singleton. The <see cref="PdfDocument"/> it splits, on the other hand, belongs to one thread at a time.
/// </remarks>
public sealed class PdfSplitter : IPdfSplitter
{
    /// <summary>
    /// The most entries the parts' reports list in all of <see cref="CatalogCodes"/>, and the most they list of the others: past
    /// it, an entry counts those of a code, so that a small file of many pages, whose every part meets the same faults, does not
    /// fill the memory. Apart, so that what the parts leave to each other hides nothing a part lost.
    /// </summary>
    private const int MaxReported = 100_000;

    /// <summary>The codes of what the document's catalog holds and a part does not, as many as the document has.</summary>
    private static readonly HashSet<PdfOperationCode> CatalogCodes =
    [
        PdfOperationCode.OutlineItemDropped,
        PdfOperationCode.OutlineDestinationRemoved,
        PdfOperationCode.NamedDestinationRemoved,
        PdfOperationCode.FieldRemoved,
    ];

    /// <summary>Initializes a splitter.</summary>
    /// <param name="options">Where each part starts, how it is named and written; <see cref="PdfSplitOptions.Default"/> when null.</param>
    // A null or a new() converts to a callback too: the options come first, so that a call that gives either stays one.
    [OverloadResolutionPriority(1)]
    public PdfSplitter(PdfSplitOptions? options = null) => Options = options ?? PdfSplitOptions.Default;

    /// <summary>Initializes a splitter with the options <paramref name="configure"/> builds.</summary>
    /// <param name="configure">Sets where each part starts, how it is named and written, from <see cref="PdfSplitOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfSplitter(Action<PdfSplitOptionsBuilder> configure)
        : this(PdfSplitOptionsBuilder.Apply(PdfSplitOptions.Default, configure))
    {
    }

    /// <inheritdoc/>
    public PdfSplitOptions Options { get; }

    /// <summary>Finds the parts <paramref name="document"/> splits into; writes nothing.</summary>
    /// <param name="document">The document, one <see cref="PdfReader"/> opened, which the caller keeps open until the plan is written.</param>
    /// <param name="progress">
    /// Where the analysis reports how far it has gone, or null: <see cref="PdfProgressStage.Analyzing"/>, one unit a page of a
    /// part. It is called on the analysis's thread, in the middle of the work, and must not touch the document.
    /// </param>
    /// <param name="cancellationToken">Cancels the analysis, checked before each part, and before each page a split by size looks at.</param>
    /// <returns>The plan.</returns>
    /// <remarks>In the messages of the exceptions, the parts are counted from 0, and the pages from 1.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="document"/> is not one <see cref="PdfReader"/> opened, or has no page; or a range names no page, a page
    /// twice, or a label the document lacks.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">A range names a page the document does not have.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="document"/> was disposed.</exception>
    /// <exception cref="PdfEncryptedException"><paramref name="document"/> is encrypted.</exception>
    /// <exception cref="PdfSignatureInvalidationException">
    /// The document is certified and <see cref="PdfSplitOptions.CertifiedParts"/> refuse it, unless the save options allow
    /// invalidating signatures; or it is signed and <see cref="PdfSplitOptions.SignedParts"/> refuse it.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// The parts read more of the document than <see cref="PdfReaderLimits.MaxSplitCatalogEntries"/>, whether limits throw or
    /// not; a read reached another of the reader's limits, which throw; or one cut a read of the document's signatures, which
    /// could then have been missed.
    /// </exception>
    /// <exception cref="PdfWriteException">A split by size cannot write a part it measures.</exception>
    /// <exception cref="IOException">The document could not be read.</exception>
    /// <exception cref="InvalidOperationException">The function that tells separators edited the document.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public IPdfSplitPlan Analyze(IPdfDocument document, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        var source = PdfDocument.Of(document, nameof(document));
        source.ThrowIfMarked();
        source.ThrowIfDisposed();

        if (source.IsEncrypted)
        {
            throw new PdfEncryptedException("The document is encrypted: copying its pages needs the file key to write its strings and streams back, which the library cannot use yet.");
        }

        var diagnosticsFrom = source.Diagnostics.Count;
        var suppressedFrom = source.Diagnostics.SuppressedCount;
        var monitor = new OperationMonitor(progress, cancellationToken);
        monitor.Start(PdfProgressStage.Analyzing, -1);

        // Before the pages are listed, and any of them told a separator.
        PageAssemblyWriter.Settle(source, monitor);

        if (source.Pages.Count == 0)
        {
            throw new ArgumentException("The document has no page: a split makes parts of one page at least.", nameof(document));
        }

        var entries = new List<PdfOperationEntry>();
        var work = new DocumentReads();
        var found = Find(source, entries, work, monitor);
        var labels = source.Pages.Labels;
        var names = new SplitFileNames(Options.FileNames, found.Count);
        var parts = new PdfSplitPart[found.Count];
        var preludes = new PageAssemblyWriter.Prelude[found.Count];
        var settings = Settings(attachments: true);
        var reads = new PartSignatures.Reads();
        PartSignatures? form = null;
        VersionNeed? needed = null;
        var total = 0L;
        var links = Options.CrossPartLinks == PdfCrossPartLinks.Remote && found.Count > 1 ? new CrossPartTargets(source, found) : null;

        for (var p = 0; p < parts.Length; p++)
        {
            monitor.Check();
            var (pages, title) = found[p];

            // The form is searched once, and what the pages' search reads shared by the parts: a policy that refuses the
            // document refuses it here, before a byte is written.
            work.Start(source);
            PartSignatures signatures;
            VersionNeed version;

            try
            {
                (signatures, version) = PageAssemblyWriter.Inspect(source, pages, reads, PagesTaken.OfTheDocument, settings, monitor, form, needed);
                Collect(source, links, p, found[p], monitor);
            }
            finally
            {
                work.End(source);
            }

            work.ThrowIfPast(source.Reader.Guard);
            form ??= signatures;
            needed = version;
            preludes[p] = new PageAssemblyWriter.Prelude([signatures], [version]);

            var (name, changed) = names.Give(p, title, SplitFileNames.LabelOf(labels, pages[0]));
            parts[p] = new PdfSplitPart(p, title, Array.AsReadOnly(Array.ConvertAll(pages, static page => (PdfPageIndex)page)), name);

            if (changed)
            {
                entries.Add(new PdfOperationEntry(
                    PdfOperationCode.SplitFileNameChanged,
                    $"The part's file is named '{name}': the name its pattern gave is no file's, or another part's.",
                    Part: p));
            }

            total += pages.Length;
            monitor.Advance(total);
        }

        monitor.End(total);
        return new PdfSplitPlan(source, parts, preludes, new PdfOperationReport(entries))
        {
            DiagnosticsFrom = diagnosticsFrom,
            SuppressedFrom = suppressedFrom,
            Links = links,
            PruneUntil = [.. found.Select(static part => part.PruneUntil)],
            Outlines = OutlineItems.Of([.. found.Select(static part => part.Outline)]),
        };
    }

    /// <summary>
    /// Reads where the links of part <paramref name="part"/> lead, under an operation and a walk of their own, so that a read a
    /// limit cut is refused rather than leave out a destination the part's file would then name.
    /// </summary>
    private static void Collect(PdfDocument document, CrossPartTargets? links, int part, SplitPages pages, OperationMonitor monitor)
    {
        if (links is null)
        {
            return;
        }

        var started = 0;
        var walked = 0;

        try
        {
            PageAssemblyWriter.Begin(document, monitor.WithoutProgress(), ref started, ref walked);
            links.Collect(part, pages);
            DocumentRewriter.ThrowIfCut(document.Reader, document.Reader.WalkCutsAtBegin);
        }
        finally
        {
            PageAssemblyWriter.End([document], started, walked);
        }
    }

    /// <summary>Writes the parts of <paramref name="plan"/> into <paramref name="output"/>, one at a time.</summary>
    /// <param name="plan">A plan <see cref="Analyze"/> made, of a document still open and unchanged since.</param>
    /// <param name="output">Where the parts go.</param>
    /// <param name="progress">
    /// Where the write reports how far it has gone, or null: <see cref="PdfProgressStage.Writing"/>, one unit a page copied, out
    /// of every part's; the stage starts and ends with each part. It is called on the write's thread, in the middle of the work,
    /// and must not touch the document.
    /// </param>
    /// <param name="cancellationToken">Cancels the write, checked before each part and each page.</param>
    /// <returns>What the write of each part did.</returns>
    /// <remarks>
    /// Each part is what <see cref="IPdfPageCollection.Extract"/> writes of its pages, under this splitter's options: the pages'
    /// labels, their form fields, their logical structure, the named destinations and bookmarks that lead to them — or, in a
    /// split by bookmark, the bookmarks that open the part, with those below them, but in a part a page listed again starts
    /// (<see cref="PdfOperationCode.PageRepeated"/>). A link to a page of another part opens that
    /// part's file or is removed, as <see cref="PdfSplitOptions.CrossPartLinks"/> says of the splitter that made the plan, and
    /// is reported. The memory a write holds follows the heaviest page, not the number of
    /// parts.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="plan"/> or <paramref name="output"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="plan"/> is not one a <see cref="PdfSplitter"/> made; its document was edited since; or
    /// <paramref name="output"/> names a file the document is read from.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// Another operation runs on the document; or the function given to <see cref="PdfSplitOutput.To"/> gave no stream.
    /// </exception>
    /// <exception cref="PdfSignatureInvalidationException">
    /// The document is certified, or signed, and this splitter's policy refuses it, though the one that analyzed it took it.
    /// </exception>
    /// <exception cref="PdfWriteException">An object holds a value no file holds.</exception>
    /// <exception cref="PdfLimitExceededException">
    /// The parts read more of the document's catalog than <see cref="PdfReaderLimits.MaxSplitCatalogEntries"/>, whether limits
    /// throw or not; or a read reached another of the reader's limits, which throw.
    /// </exception>
    /// <exception cref="IOException">
    /// A file of the output exists already, and is not to be replaced: nothing was written. Or the output cannot be written, or
    /// the document's file ended before a stream's data.
    /// </exception>
    /// <exception cref="UnauthorizedAccessException">The output cannot be written.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public PdfSplitResult Write(IPdfSplitPlan plan, PdfSplitOutput output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        var task = Run(Own(plan, output), output, progress, async: false, cancellationToken);

        // A synchronous write awaits nothing: its task is complete, its result or its exception there to take.
        Debug.Assert(task.IsCompleted, "A synchronous write awaits nothing.");
        return task.GetAwaiter().GetResult();
    }

    /// <inheritdoc cref="Write"/>
    /// <summary>
    /// Writes the parts of <paramref name="plan"/> into <paramref name="output"/> as <see cref="Write"/> does, the same bytes,
    /// through asynchronous writes. Reading the document stays synchronous.
    /// </summary>
    /// <returns>The task of the write, whose result is <see cref="Write"/>'s; it fails as <see cref="Write"/> throws.</returns>
    public ValueTask<PdfSplitResult> WriteAsync(IPdfSplitPlan plan, PdfSplitOutput output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) =>
        Run(Own(plan, output), output, progress, async: true, cancellationToken); // Refused at the call, not when the task is awaited.

    /// <summary>Gives <paramref name="plan"/> as a splitter made it, refusing one whose document changed since.</summary>
    private static PdfSplitPlan Own(IPdfSplitPlan plan, PdfSplitOutput output)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(output);

        var own = plan as PdfSplitPlan
            ?? throw new ArgumentException("The plan is not one a PdfSplitter made: give the plan Analyze returned.", nameof(plan));
        own.Document.ThrowIfDisposed();

        return own.ChangeVersion == own.Document.ChangeVersion
            ? own
            : throw new ArgumentException("The document was edited since it was analyzed. Analyze it again.", nameof(plan));
    }

    private async ValueTask<PdfSplitResult> Run(PdfSplitPlan plan, PdfSplitOutput output, IProgress<PdfProgress>? progress, bool async, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var share = progress is null ? null : new PartProgress(progress, plan.Parts.Sum(static part => (long)part.Pages.Count));
        var results = new PdfSplitPartResult[plan.Parts.Count];
        var attached = AttachedFiles(plan.Document);
        var from = (Count: plan.DiagnosticsFrom, Suppressed: plan.SuppressedFrom);
        var reads = new DocumentReads();
        var room = (Catalog: MaxReported, Own: MaxReported);
        var settings = Settings(attachments: true) with { Reads = reads };
        var target = SplitTarget.Of(output, plan);
        var finished = false;

        try
        {
            foreach (var part in plan.Parts)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var carries = Carries(part.Index);
                var stream = await target.OpenAsync(part, async, cancellationToken).ConfigureAwait(false);
                PdfSaveResult written;

                try
                {
                    // The caller's code runs between two parts, as it opens the stream of one or takes the progress.
                    _ = Own(plan, output);
                    PageAssemblyWriter.Part[] pages = [new(plan.Document, Numbers(part.Pages))];
                    var monitor = new OperationMonitor(share, cancellationToken);
                    var under = settings with
                    {
                        DocumentAttachments = carries,
                        CrossPart = plan.Links?.For(part.Index, plan.Parts),
                        OutlineItems = plan.Outlines[part.Index],
                    };
                    reads.PruneUntil = plan.PruneUntil[part.Index];
                    reads.Start(plan.Document);

                    try
                    {
                        written = async
                            ? await PageAssemblyWriter.WriteAsync(pages, stream, Options.SaveOptions, monitor, under, plan.Preludes[part.Index], [], cancellationToken).ConfigureAwait(false)
                            : PageAssemblyWriter.Write(pages, stream, Options.SaveOptions, monitor, under, prelude: plan.Preludes[part.Index]);
                    }
                    finally
                    {
                        reads.End(plan.Document);
                    }

                    reads.ThrowIfPast(plan.Document.Reader.Guard);
                }
                catch
                {
                    await Quietly(target.AbandonAsync(stream, async)).ConfigureAwait(false);
                    throw;
                }

                await target.CompleteAsync(part, stream, async).ConfigureAwait(false);
                results[part.Index] = new PdfSplitPartResult(part, written.BytesWritten, Report(written, plan.Document, from, carries ? 0 : attached, reads.Unlisted, ref room));
                from = (plan.Document.Diagnostics.Count, plan.Document.Diagnostics.SuppressedCount);

                if (share is not null)
                {
                    share.Before += part.Pages.Count;
                }
            }

            await target.FinishAsync(async).ConfigureAwait(false);
            finished = true;
        }
        finally
        {
            if (finished)
            {
                await target.CloseAsync(async).ConfigureAwait(false);
            }
            else
            {
                await Quietly(target.CloseAsync(async)).ConfigureAwait(false);
            }
        }

        return new PdfSplitResult(results);
    }

    /// <summary>
    /// Awaits the release of what a write that failed held, whose own failure is let go: a caller's stream may refuse to close
    /// incomplete, and what the caller needs is the failure before it, a cancellation included.
    /// </summary>
    private static async ValueTask Quietly(ValueTask release)
    {
        try
        {
            await release.ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Any failure of the release: the one being thrown is what the caller needs.
        catch (Exception)
#pragma warning restore CA1031
        {
        }
    }

    /// <summary>
    /// Finds the pages of each part, reporting what the strategy met into <paramref name="entries"/>, and counting in
    /// <paramref name="work"/> what it reads of the document to find them.
    /// </summary>
    private List<SplitPages> Find(PdfDocument document, List<PdfOperationEntry> entries, DocumentReads work, OperationMonitor monitor)
    {
        if (Options.Strategy is PdfRangeSplitStrategy given)
        {
            return ByRanges(document, given, entries);
        }

        var count = document.Pages.Count;
        var repeated = new RepeatedPages(document.Pages.Listed());
        var parts = Options.Strategy switch
        {
            PdfPageCountSplitStrategy pages => ByPageCount(count, pages.PagesPerPart, repeated),
            PdfLabelSplitStrategy => ByLabels(document.Pages.Labels, count, entries, repeated),
            PdfOutlineSplitStrategy outline => ByOutline(document.Outline, outline.Level, count, entries, repeated),
            PdfSeparatorSplitStrategy separated => BySeparator(document, separated.Separator, entries, repeated, work, monitor),
            PdfSizeSplitStrategy size => BySize(document, size.MaxPartLength, entries, repeated, work, monitor),
            PdfRangeSplitStrategy => throw new UnreachableException(),
        };

        if (repeated.Count > 0)
        {
            entries.Add(new PdfOperationEntry(
                PdfOperationCode.PageRepeated,
                Text($"The page tree lists again {CountText.Of(repeated.Count, "page", "pages")} the part before holds: each starts another part, page {repeated.First.Page + 1} the first."),
                PageIndex: (PdfPageIndex)repeated.First.Page,
                Part: repeated.First.Part));
        }

        return parts;
    }

    /// <summary>
    /// Adds to <paramref name="parts"/> the pages from <paramref name="start"/> up to <paramref name="end"/>, excluded: one part, or
    /// several where the page tree repeats a page among them.
    /// </summary>
    private static void Add(List<SplitPages> parts, RepeatedPages repeated, int start, int end, Func<int, int, SplitPages> titled)
    {
        for (var from = start; from < end;)
        {
            if (from > start)
            {
                repeated.Start(from, parts.Count);
            }

            var to = Math.Min(end, repeated.End(from));
            parts.Add(titled(from, to));
            from = to;
        }
    }

    /// <summary>Says what becomes of a document its strategy found nowhere to split.</summary>
    private static string Unsplit(List<SplitPages> parts, string whole) =>
        parts.Count == 1 ? whole : "only the pages its tree lists again start a part";

    private List<SplitPages> ByOutline(PdfOutline outline, int level, int count, List<PdfOperationEntry> entries, RepeatedPages repeated)
    {
        var (found, left, reordered) = OutlineSplit.Find(outline, level, count, joined: Options.FrontMatter == PdfSplitFrontMatter.FirstPart);
        var parts = new List<SplitPages>(found.Count);

        if (outline.IsCut)
        {
            entries.Add(new PdfOperationEntry(
                PdfOperationCode.OutlineCut,
                $"A limit of the reader stopped the reading of the outline: the items past it start no part{(found is [{ Mark: < 0 }] ? string.Empty : ", and are in none")}."));
        }

        var front = found[0].Mark < 0 ? found[0].End : found[0].Mark;

        if (found is [{ Mark: < 0 }])
        {
            Add(parts, repeated, 0, count, SplitPages.Numbered);

            if (count > 1)
            {
                entries.Add(new PdfOperationEntry(
                    PdfOperationCode.SplitBoundaryMissing,
                    Text($"No bookmark of level {level} leads to a page of the document: {Unsplit(parts, "one part holds it whole")}.")));
            }

            return parts;
        }

        if (front > 0)
        {
            entries.Add(new PdfOperationEntry(
                PdfOperationCode.SplitFrontMatter,
                Text($"{CountText.Of(front, "page comes", "pages come")} before the first bookmark of level {level}: {(found[0].Mark < 0 ? "a part holds what precedes it" : "the part it opens starts there")}."),
                PageIndex: (PdfPageIndex)0,
                Part: 0));
        }

        foreach (var part in found)
        {
            var first = parts.Count;
            Add(parts, repeated, part.First, part.End, part.Openers is [var opener, ..] && !string.IsNullOrWhiteSpace(opener.Title)
                ? (start, end) => SplitPages.Titled(start, end, start == part.First ? opener.Title : SplitPages.Again(opener.Title))
                : SplitPages.Numbered);

            // Where a repeated page cuts it, its bookmarks go with the page they mark, which the pages joined before it may be
            // parted from; the parts after that one carry the bookmarks that lead to their pages, as where no bookmark cuts. Pages no
            // bookmark opens carry none, unless some go with them, which then lead to one of their parts.
            var opened = part.Mark < 0 ? first : parts.FindIndex(first, held => held.Pages[^1] >= part.Mark);
            IReadOnlyList<PdfOutlineItem>? apart = part.Items.Count > part.Openers.Count ? null : [];

            for (var at = first; at < (part.Mark < 0 ? parts.Count : opened + 1); at++)
            {
                parts[at] = parts[at] with { Outline = at == opened ? part.Outline() : apart };
            }

            if (part.Openers.Count > 1)
            {
                entries.Add(new PdfOperationEntry(
                    PdfOperationCode.SplitBoundariesJoined,
                    Text($"{part.Openers.Count} bookmarks of level {level} lead to page {part.Mark + 1}: they open one part."),
                    PageIndex: (PdfPageIndex)part.Mark,
                    Part: opened));
            }
        }

        if (reordered > 0)
        {
            entries.Add(new PdfOperationEntry(
                PdfOperationCode.SplitBoundariesReordered,
                Text($"{CountText.Of(reordered, "bookmark leads", "bookmarks lead")} to a page before one an earlier bookmark leads to: the parts are in the order of the pages.")));
        }

        if (left > 0)
        {
            entries.Add(new PdfOperationEntry(
                PdfOperationCode.OutlineItemDropped,
                Text($"{CountText.Of(left, "outline item is", "outline items are")} in no part's outline: above level {level}, or leading to no page.")));
        }

        return parts;
    }

    /// <summary>What a caller whose range names a page twice can do.</summary>
    private const string RangeAdvice = "Name it in another range instead";

    private static List<SplitPages> ByRanges(PdfDocument document, PdfRangeSplitStrategy strategy, List<PdfOperationEntry> entries)
    {
        var parts = new List<SplitPages>(strategy.Selections.Count);
        var taken = new bool[document.Pages.Count];

        foreach (var selection in strategy.Selections)
        {
            var pages = PdfAssembler.Select(new PdfAssemblyPartOptions { Pages = selection }, document, parts.Count, nameof(document), RangeAdvice);
            PdfAssembler.RefuseRepeated(document, pages, parts.Count, nameof(document), RangeAdvice);

            foreach (var page in pages)
            {
                taken[page] = true;
            }

            parts.Add(SplitPages.Listed(pages));
        }

        if (Array.IndexOf(taken, false) is >= 0 and var first)
        {
            var left = taken.Count(static page => !page);
            entries.Add(new PdfOperationEntry(
                PdfOperationCode.SplitPagesLeftOut,
                Text($"{left} {(left == 1 ? "page of the document is" : "pages of the document are")} in no part, page {first + 1} the first."),
                PageIndex: (PdfPageIndex)first));
        }

        return parts;
    }

    private static List<SplitPages> ByPageCount(int count, int pagesPerPart, RepeatedPages repeated)
    {
        var parts = new List<SplitPages>(((count - 1) / pagesPerPart) + 1);

        for (var start = 0L; start < count; start += pagesPerPart)
        {
            Add(parts, repeated, (int)start, (int)Math.Min(start + pagesPerPart, count), SplitPages.Numbered);
        }

        return parts;
    }

    private List<SplitPages> BySeparator(PdfDocument document, PdfPageSeparator separator, List<PdfOperationEntry> entries, RepeatedPages repeated, DocumentReads work, OperationMonitor monitor)
    {
        var count = document.Pages.Count;
        var separators = Separators(document, separator, work, monitor);
        var found = separators.Count(static page => page);
        var kept = Options.Separators == PdfSplitSeparators.Keep;
        var parts = new List<SplitPages>();
        var runs = 0;

        // Where the pages of the part being put together start, its separators first where they are kept.
        var start = kept ? 0 : Next(separators, 0, separator: false);

        while (start < count)
        {
            var content = Next(separators, start, separator: false);
            var end = Next(separators, content, separator: true);
            var next = Next(separators, end, separator: false);
            Add(parts, repeated, start, kept && next == count ? count : end, SplitPages.Numbered);
            runs++;
            start = kept && next < count ? end : next;
        }

        if (runs == 0)
        {
            Add(parts, repeated, 0, count, SplitPages.Numbered);
        }
        else if (found > 0 && !kept)
        {
            entries.Add(new PdfOperationEntry(
                PdfOperationCode.SplitPagesLeftOut,
                Text($"{found} {(found == 1 ? "separator is" : "separators are")} in no part, page {Next(separators, 0, separator: true) + 1} the first."),
                PageIndex: (PdfPageIndex)Next(separators, 0, separator: true)));
        }

        if (runs <= 1 && count > 1)
        {
            entries.Add(new PdfOperationEntry(
                PdfOperationCode.SplitBoundaryMissing,
                found == count
                    ? $"Every page is a separator: {Unsplit(parts, "one part holds the whole document")}."
                    : $"No separator lies between two pages of the document: {Unsplit(parts, "one part holds all those that are in one")}."));
        }

        return parts;
    }

    /// <summary>Gives the first page from <paramref name="from"/> on that is a separator, or is none; the number of pages where there is no such page.</summary>
    private static int Next(bool[] separators, int from, bool separator) =>
        Array.IndexOf(separators, separator, from) is >= 0 and var at ? at : separators.Length;

    /// <summary>Gives whether each page of <paramref name="document"/> is a separator.</summary>
    private static bool[] Separators(PdfDocument document, PdfPageSeparator separator, DocumentReads work, OperationMonitor monitor)
    {
        var separators = new bool[document.Pages.Count];
        var unedited = document.ChangeVersion;
        var blank = new BlankPages(document, work);

        for (var page = 0; page < separators.Length; page++)
        {
            monitor.Check();
            var read = document.Pages[(PdfPageIndex)page];
            separators[page] = separator switch
            {
                PdfBlankPageSeparator => blank.IsBlank(read, monitor),
                PdfChosenPageSeparator chosen => chosen.IsSeparator(read),
            };

            if (document.ChangeVersion != unedited)
            {
                throw new InvalidOperationException("The document was edited while it was analyzed: what tells the separators of a split must not edit it.");
            }
        }

        return separators;
    }

    private List<SplitPages> BySize(PdfDocument document, long most, List<PdfOperationEntry> entries, RepeatedPages repeated, DocumentReads work, OperationMonitor monitor)
    {
        var parts = new List<SplitPages>();
        CrossPartTargets? links = null;
        LongestFileName? longest = null;

        // By the page a measure of the part ends before.
        var pruned = new Dictionary<int, PruneExtent>(SeededComparer.Instance);
        var packer = new SplitPacker(document.Pages.Count, most, new PageLengths(document, Check), Measure)
        {
            WholeFirst = document.Source.Length <= most,
            End = repeated.End,
        };

        // What the estimates read counts as what the measures do, each part's again.
        work.Start(document);

        try
        {
            if (Options.CrossPartLinks == PdfCrossPartLinks.Remote && document.Pages.Count > 1)
            {
                (links, longest) = Links();
            }

            foreach (var (start, end, over) in packer.Pack())
            {
                if (over)
                {
                    entries.Add(new PdfOperationEntry(
                        PdfOperationCode.SplitPageOverSize,
                        Text($"Page {start + 1} alone makes a part of more than {CountText.Bytes(most)}."),
                        PageIndex: (PdfPageIndex)start,
                        Part: parts.Count));
                }

                if (start > 0 && repeated.End(parts[^1].Pages[0]) == start)
                {
                    repeated.Start(start, parts.Count);
                }

                parts.Add(SplitPages.Numbered(start, end) with { PruneUntil = pruned[end] });
                pruned.Clear();
            }
        }
        finally
        {
            work.End(document);
        }

        return parts;

        (CrossPartTargets Links, LongestFileName Longest) Links()
        {
            List<SplitPages> pages = [.. Enumerable.Range(0, document.Pages.Count).Select(static page => SplitPages.Numbered(page, page + 1))];
            var targets = new CrossPartTargets(document, pages);

            for (var page = 0; page < pages.Count; page++)
            {
                Check();
                Collect(document, targets, page, pages[page], monitor);

                // Each page may be a part: annotations pages share are looked up for each, and count for each.
                work.End(document);
                work.Start(document);
            }

            return (targets, LongestFileName.Of(Options.FileNames, document.Pages.Count, document.Pages.Labels, Check));
        }

        void Check()
        {
            work.ThrowIfPast(document.Reader.Guard);
            monitor.Check();
        }

        long Measure(int start, int end, int part, long stop)
        {
            work.End(document);
            work.Start(document);
            work.PrunedUntil = null;
            var measured = new MeasuringStream(stop);
            PageAssemblyWriter.Part[] pages = [new(document, SplitPages.Numbered(start, end).Pages)];

            try
            {
                _ = PageAssemblyWriter.Write(pages, measured, Options.SaveOptions, monitor.WithoutProgress(), Settings(Carries(part)) with
                {
                    Reads = work,

                    // Which parts the others are is not known yet: every link to a page left out is taken for one across parts.
                    CrossPart = end - start < document.Pages.Count && longest is { } name ? links?.ForPages(start, end, name.For) : null,
                });
            }
            catch (IOException) when (measured.Stopped)
            {
                // Longer than is worth knowing.
            }

            pruned[end] = work.PrunedUntil ?? PruneExtent.Whole;
            return measured.Written;
        }
    }

    /// <summary>Gives whether part <paramref name="part"/> carries the files attached to the document as a whole.</summary>
    private bool Carries(int part) =>
        Options.Attachments == PdfSplitAttachments.EveryPart || (Options.Attachments == PdfSplitAttachments.FirstPart && part == 0);

    private static List<SplitPages> ByLabels(PdfPageLabels labels, int count, List<PdfOperationEntry> entries, RepeatedPages repeated)
    {
        var parts = new List<SplitPages>();
        var start = 0;
        PdfPageLabelRange? current = null;

        foreach (var range in labels.Ranges)
        {
            var at = (int)range.StartIndex; // Always a page of the document: the labels are read without the ranges past the last.

            // A range that numbers on, or again, in the same style and with the same prefix starts no part.
            if (at > start && (current is null || range.Style != current.Style || !string.Equals(range.Prefix, current.Prefix, StringComparison.Ordinal)))
            {
                Add(parts, repeated, start, at, Titled);
                start = at;
            }

            current = range;
        }

        var changes = start > 0;
        Add(parts, repeated, start, count, Titled);

        if (!changes && count > 1)
        {
            entries.Add(new PdfOperationEntry(
                PdfOperationCode.SplitBoundaryMissing,
                $"The style and the prefix of the pages' labels never change: {Unsplit(parts, "one part holds the whole document")}."));
        }

        return parts;

        SplitPages Titled(int first, int end) => SplitPages.Labeled(first, end, labels);
    }

    /// <summary>Counts the files attached to <paramref name="document"/> as a whole.</summary>
    private static int AttachedFiles(PdfDocument document) =>
        document.Attachments.Count(static attachment => attachment.Level == PdfAttachmentLevel.Document);

    /// <summary>Gives a part's report: what the write reports, the diagnostics raised since <paramref name="from"/>, the writer's.</summary>
    private static PdfOperationReport Report(PdfSaveResult written, PdfDocument document, (int Count, int Suppressed) from, int leftOut, Dictionary<PdfOperationCode, int> unlisted, ref (int Catalog, int Own) room)
    {
        var raised = document.Diagnostics;
        var diagnostics = new List<PdfOperationDiagnostic>();

        for (var i = from.Count; i < raised.Count; i++)
        {
            diagnostics.Add(new PdfOperationDiagnostic(raised[i]));
        }

        foreach (var diagnostic in written.Diagnostics)
        {
            diagnostics.Add(new PdfOperationDiagnostic(diagnostic));
        }

        var entries = Shortened(written.Report.Entries, unlisted, ref room);

        if (leftOut > 0)
        {
            entries.Add(new PdfOperationEntry(
                PdfOperationCode.SplitAttachmentsLeftOut,
                Text($"{leftOut} {(leftOut == 1 ? "file" : "files")} attached to the document as a whole {(leftOut == 1 ? "is" : "are")} not in this part.")));
        }

        return new PdfOperationReport(entries, diagnostics, written.Diagnostics.SuppressedCount + raised.SuppressedCount - from.Suppressed);
    }

    /// <summary>
    /// Gives <paramref name="entries"/> with the first of those that say what of the whole document's catalog the part does not
    /// hold, and one counting the others, <paramref name="unlisted"/> among them: each part leaves out what every other holds, so that a volume of ten thousand pages
    /// and as many bookmarks, split by page, would keep a hundred million entries. All are listed as far as
    /// <paramref name="room"/>, what is left of <see cref="MaxReported"/>, allows.
    /// </summary>
    private static List<PdfOperationEntry> Shortened(IReadOnlyList<PdfOperationEntry> entries, Dictionary<PdfOperationCode, int> unlisted, ref (int Catalog, int Own) room)
    {
        var kept = new List<PdfOperationEntry>();
        var codes = new Dictionary<PdfOperationCode, (int Listed, int Left)>();

        foreach (var entry in entries)
        {
            var (listed, left) = codes.GetValueOrDefault(entry.Code);
            var catalog = CatalogCodes.Contains(entry.Code);
            ref var rest = ref catalog ? ref room.Catalog : ref room.Own;

            if (rest > 0 && (listed < DocumentReads.MaxListed || !catalog))
            {
                kept.Add(entry);
                rest--;
                listed++;
            }
            else
            {
                left++;
            }

            codes[entry.Code] = (listed, left);
        }

        // A code counted without its entries has the first of them in the list already.
        foreach (var (code, more) in unlisted)
        {
            codes[code] = codes[code] with { Left = codes[code].Left + more };
        }

        foreach (var (code, (listed, left)) in codes)
        {
            if (left > 0)
            {
                kept.Add(new PdfOperationEntry(code, listed == 0
                    ? Text($"{CountText.Of(left, "entry", "entries")} of this code, not listed: the reports of the parts before list {MaxReported} of its kind already.")
                    : Text($"{left} more, as the {CountText.Of(listed, "entry", "entries")} of this code before.")));
            }
        }

        return kept;
    }

    private static int[] Numbers(IReadOnlyList<PdfPageIndex> pages)
    {
        var numbers = new int[pages.Count];

        for (var i = 0; i < numbers.Length; i++)
        {
            numbers[i] = pages[i];
        }

        return numbers;
    }

    private AssemblySettings Settings(bool attachments) => AssemblySettings.For(Options.SaveOptions) with
    {
        PageLabels = Options.PageLabels,
        Structure = Options.Structure,
        SignedParts = AssemblySettings.SignedPart(Options.SaveOptions, Options.SignedParts),
        CertifiedParts = AssemblySettings.CertifiedPart(Options.SaveOptions, Options.CertifiedParts),
        DocumentAttachments = attachments,
    };

    private static string Text(DefaultInterpolatedStringHandler text) => string.Create(CultureInfo.InvariantCulture, ref text);
}
