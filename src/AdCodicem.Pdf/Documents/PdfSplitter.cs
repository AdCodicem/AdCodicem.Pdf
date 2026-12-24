using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;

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
    /// <summary>The most entries of each of <see cref="CatalogCodes"/> a part's report lists.</summary>
    private const int MaxListed = 10;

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
    /// <param name="cancellationToken">Cancels the analysis, checked before each part.</param>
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
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public IPdfSplitPlan Analyze(IPdfDocument document, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        var source = PdfDocument.Of(document, nameof(document));
        source.ThrowIfDisposed();

        if (source.IsEncrypted)
        {
            throw new PdfEncryptedException("The document is encrypted: copying its pages needs the file key to write its strings and streams back, which the library cannot use yet.");
        }

        var diagnosticsFrom = source.Diagnostics.Count;
        var suppressedFrom = source.Diagnostics.SuppressedCount;
        var monitor = new OperationMonitor(progress, cancellationToken);
        monitor.Start(PdfProgressStage.Analyzing, -1);

        if (source.Pages.Count == 0)
        {
            throw new ArgumentException("The document has no page: a split makes parts of one page at least.", nameof(document));
        }

        var entries = new List<PdfOperationEntry>();
        var found = Find(source, entries);
        var labels = source.Pages.Labels;
        var names = new SplitFileNames(Options.FileNames, found.Count);
        var parts = new PdfSplitPart[found.Count];
        var preludes = new PageAssemblyWriter.Prelude[found.Count];
        var settings = Settings(attachments: true);
        var reads = new PartSignatures.Reads();
        var work = new DocumentReads();
        PartSignatures? form = null;
        VersionNeed? needed = null;
        var total = 0L;

        for (var p = 0; p < parts.Length; p++)
        {
            monitor.Check();
            var (pages, title) = found[p];
            PdfAssembler.RefuseRepeated(source, pages, p, nameof(document));

            // The form is searched once, and what the pages' search reads shared by the parts: a policy that refuses the
            // document refuses it here, before a byte is written.
            work.Start(source);
            PartSignatures signatures;
            VersionNeed version;

            try
            {
                (signatures, version) = PageAssemblyWriter.Inspect(source, pages, form, reads, p, found.Count > 1, needed, settings, monitor);
            }
            finally
            {
                work.End(source);
            }

            work.ThrowIfPast(source.Reader.Guard);
            form ??= signatures;
            needed = version;
            preludes[p] = new PageAssemblyWriter.Prelude([signatures], [version]);

            var label = SplitPages.Label(labels, pages[0]);
            var (name, changed) = names.Give(p, title, label.Length > 0 ? label : (pages[0] + 1).ToString(CultureInfo.InvariantCulture));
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
        return new PdfSplitPlan(source, parts, preludes, new PdfOperationReport(entries)) { DiagnosticsFrom = diagnosticsFrom, SuppressedFrom = suppressedFrom };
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
    /// labels, their form fields, their logical structure, the named destinations and bookmarks that lead to them. A link to a
    /// page of another part is removed, and reported. The memory a write holds follows the heaviest page, not the number of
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
                var carries = Options.Attachments == PdfSplitAttachments.EveryPart || (Options.Attachments == PdfSplitAttachments.FirstPart && part.Index == 0);
                var stream = await target.OpenAsync(part, async, cancellationToken).ConfigureAwait(false);
                PdfSaveResult written;

                try
                {
                    // The caller's code runs between two parts, as it opens the stream of one or takes the progress.
                    _ = Own(plan, output);
                    PageAssemblyWriter.Part[] pages = [new(plan.Document, Numbers(part.Pages))];
                    var monitor = new OperationMonitor(share, cancellationToken);
                    var under = settings with { DocumentAttachments = carries };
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
                results[part.Index] = new PdfSplitPartResult(part, written.BytesWritten, Report(written, plan.Document, from, carries ? 0 : attached, ref room));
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

    /// <summary>Finds the pages of each part, reporting what the strategy met into <paramref name="entries"/>.</summary>
    private List<SplitPages> Find(PdfDocument document, List<PdfOperationEntry> entries)
    {
        var count = document.Pages.Count;
        return Options.Strategy switch
        {
            PdfRangeSplitStrategy ranges => ByRanges(document, ranges, entries),
            PdfPageCountSplitStrategy pages => ByPageCount(count, pages.PagesPerPart),
            PdfLabelSplitStrategy => ByLabels(document.Pages.Labels, count, entries),
        };
    }

    private static List<SplitPages> ByRanges(PdfDocument document, PdfRangeSplitStrategy strategy, List<PdfOperationEntry> entries)
    {
        var parts = new List<SplitPages>(strategy.Selections.Count);
        var taken = new bool[document.Pages.Count];

        foreach (var selection in strategy.Selections)
        {
            var pages = PdfAssembler.Select(new PdfAssemblyPartOptions { Pages = selection }, document, parts.Count, nameof(document));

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

    private static List<SplitPages> ByPageCount(int count, int pagesPerPart)
    {
        var parts = new List<SplitPages>(((count - 1) / pagesPerPart) + 1);

        for (var start = 0L; start < count; start += pagesPerPart)
        {
            parts.Add(SplitPages.Numbered((int)start, (int)Math.Min(start + pagesPerPart, count)));
        }

        return parts;
    }

    private static List<SplitPages> ByLabels(PdfPageLabels labels, int count, List<PdfOperationEntry> entries)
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
                parts.Add(SplitPages.Labeled(start, at, labels));
                start = at;
            }

            current = range;
        }

        parts.Add(SplitPages.Labeled(start, count, labels));

        if (parts.Count == 1 && count > 1)
        {
            entries.Add(new PdfOperationEntry(
                PdfOperationCode.SplitBoundaryMissing,
                "The style and the prefix of the pages' labels never change: one part holds the whole document."));
        }

        return parts;
    }

    /// <summary>Counts the files attached to <paramref name="document"/> as a whole.</summary>
    private static int AttachedFiles(PdfDocument document) =>
        document.Attachments.Count(static attachment => attachment.Level == PdfAttachmentLevel.Document);

    /// <summary>Gives a part's report: what the write reports, the diagnostics raised since <paramref name="from"/>, the writer's.</summary>
    private static PdfOperationReport Report(PdfSaveResult written, PdfDocument document, (int Count, int Suppressed) from, int leftOut, ref (int Catalog, int Own) room)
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

        var entries = Shortened(written.Report.Entries, ref room);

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
    /// hold, and one counting the others: each part leaves out what every other holds, so that a volume of ten thousand pages
    /// and as many bookmarks, split by page, would keep a hundred million entries. All are listed as far as
    /// <paramref name="room"/>, what is left of <see cref="MaxReported"/>, allows.
    /// </summary>
    private static List<PdfOperationEntry> Shortened(IReadOnlyList<PdfOperationEntry> entries, ref (int Catalog, int Own) room)
    {
        var kept = new List<PdfOperationEntry>();
        var codes = new Dictionary<PdfOperationCode, (int Listed, int Left)>();

        foreach (var entry in entries)
        {
            var (listed, left) = codes.GetValueOrDefault(entry.Code);
            var catalog = CatalogCodes.Contains(entry.Code);
            ref var rest = ref catalog ? ref room.Catalog : ref room.Own;

            if (rest > 0 && (listed < MaxListed || !catalog))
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
        SignedParts = Options.SignedParts,
        CertifiedParts = Options.SaveOptions.AllowInvalidatingSignatures ? PdfCertifiedPartPolicy.Insist : Options.CertifiedParts,
        DocumentAttachments = attachments,
    };

    private static string Text(DefaultInterpolatedStringHandler text) => string.Create(CultureInfo.InvariantCulture, ref text);
}
