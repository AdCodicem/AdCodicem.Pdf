using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Images;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Metadata;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Makes one document of several under the options it was built with (M06, ADR 63): <see cref="Analyze"/> reads every part
/// and plans their assembly; <see cref="Write(IPdfAssemblyPlan, Stream, IProgress{PdfProgress}?, CancellationToken)"/> writes the document the plan makes and reports what it changed beyond what was
/// asked.
/// </summary>
/// <remarks>
/// An assembler holds no state beyond its options, so one instance serves any number of threads and can be registered as a
/// singleton. A <see cref="PdfDocument"/> given as a part, on the other hand, belongs to one thread at a time, its reading by
/// an assembly included.
/// </remarks>
public sealed class PdfAssembler : IPdfAssembler
{
    /// <summary>Initializes an assembler.</summary>
    /// <param name="options">How to read the parts and write the document; <see cref="PdfAssemblyOptions.Default"/> when null.</param>
    /// <exception cref="ArgumentException"><see cref="PdfAssemblyOptions.Metadata"/> is no packet the library can edit, as it says.</exception>
    // A null or a new() converts to a callback too: the options come first, so that a call that gives either stays one.
    [OverloadResolutionPriority(1)]
    public PdfAssembler(PdfAssemblyOptions? options = null)
    {
        Options = options ?? PdfAssemblyOptions.Default;

        if (!Options.Metadata.IsEmpty)
        {
            _metadata = XmpPacketReader.Read(Options.Metadata.Span, out var reason)
                ?? throw new ArgumentException(Text($"PdfAssemblyOptions.Metadata is no XMP packet the library can edit: {reason}."), nameof(options));
        }
    }

    /// <summary>Initializes an assembler with the options <paramref name="configure"/> builds.</summary>
    /// <param name="configure">Sets how to read the parts and write the document, from <see cref="PdfAssemblyOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    /// <exception cref="ArgumentException"><see cref="PdfAssemblyOptions.Metadata"/> is no packet the library can edit, as it says.</exception>
    public PdfAssembler(Action<PdfAssemblyOptionsBuilder> configure)
        : this(PdfAssemblyOptionsBuilder.Apply(PdfAssemblyOptions.Default, configure))
    {
    }

    /// <summary>The packet <see cref="PdfAssemblyOptions.Metadata"/> gives, as it reads; null where it gives none.</summary>
    private readonly XmpPacket? _metadata;

    /// <inheritdoc/>
    public PdfAssemblyOptions Options { get; }

    /// <summary>Reads every part of <paramref name="parts"/>, in order, and plans their assembly; writes nothing.</summary>
    /// <param name="parts">The parts, in the order their pages are to follow one another; one at least.</param>
    /// <param name="progress">
    /// Where the analysis reports how far it has gone, or null: <see cref="PdfProgressStage.Analyzing"/>, one unit a page taken.
    /// It is called on the analysis's thread, in the middle of the work, and must not touch a part's document.
    /// </param>
    /// <param name="cancellationToken">Cancels the analysis, checked before each part is read.</param>
    /// <returns>The plan: each part's pages, in order.</returns>
    /// <remarks>
    /// Each part given as a file or a stream is opened, read and closed before the next is opened. In the messages of the
    /// exceptions, the parts are counted from 0, and the pages a selection names from 1, as its text counts them.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="parts"/> is null, or holds a null part.</exception>
    /// <exception cref="ArgumentException">
    /// No part is given; a part takes no page — its document has none, or its selection names none —, names one page twice, or
    /// takes a page object its page tree lists twice; its selection names a label or a bookmark its document lacks; a part's document is not
    /// one <see cref="PdfReader"/> opened; <see cref="PdfAssemblyOptions.PageOrder"/> is <see cref="PdfPageOrder.Duplex"/>, and
    /// the parts are not two.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">A part names a page its document does not have.</exception>
    /// <exception cref="InvalidOperationException">A part's stream factory gave no stream, or, for an image, one that does not read and seek.</exception>
    /// <exception cref="OverflowException">The parts take more than <see cref="int.MaxValue"/> pages in all.</exception>
    /// <exception cref="ObjectDisposedException">A part's document was disposed.</exception>
    /// <exception cref="PdfFormatException">A part's file holds no object.</exception>
    /// <exception cref="PdfImageException">
    /// A part's image file is of no format the library makes a page of, uses a feature PDF cannot hold, or has damaged headers.
    /// </exception>
    /// <exception cref="PdfEncryptedException">A part's document is encrypted.</exception>
    /// <exception cref="PdfSignatureInvalidationException">
    /// A part is certified and <see cref="PdfAssemblyOptions.CertifiedParts"/> refuse it, unless the save options allow
    /// invalidating signatures; or a part is signed and <see cref="PdfAssemblyOptions.SignedParts"/> refuse it.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">A read reached one of the reader's limits, which throw; or cut a read of a
    /// part's signatures, which could then have been missed; or an image takes more pieces of its file than
    /// <see cref="PdfReaderLimits.MaxImagePieces"/>, or its samples or its color profile, decoded, past
    /// <see cref="PdfReaderLimits.MaxDecodedStreamLength"/>.</exception>
    /// <exception cref="IOException">A part's file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">A part's path is a directory, or a file the caller may not read.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public IPdfAssemblyPlan Analyze(IReadOnlyList<PdfAssemblyPart> parts, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(parts);

        if (parts.Count == 0)
        {
            throw new ArgumentException("No part is given: an assembly takes one part at least.", nameof(parts));
        }

        CheckOrder(parts.Count, nameof(parts));
        var analysis = new Analysis(this, new OperationMonitor(progress, cancellationToken), parts.Count > 1, nameof(parts));

        for (var p = 0; p < parts.Count; p++)
        {
            var part = parts[p] ?? throw new ArgumentNullException(nameof(parts), Text($"Part {p} is null."));
            analysis.Check();
            using var opened = Open(part, Options.ReaderOptions, p, cancellationToken);
            analysis.Add(part, opened.Document, opened.Owned, opened.Image);
        }

        return analysis.End();
    }

    /// <summary>Refuses parts of which <see cref="PdfAssemblyOptions.PageOrder"/> takes another number.</summary>
    private void CheckOrder(int parts, string parameter)
    {
        if (Options.PageOrder is PdfDuplexPageOrder && parts != 2)
        {
            throw new ArgumentException(Text($"PdfAssemblyOptions.PageOrder is Duplex, and {parts} {(parts == 1 ? "part is" : "parts are")} given: it takes two, the fronts then the backs."), parameter);
        }
    }

    /// <summary>An analysis under way: the parts read so far, one added at a time (<see cref="Analyze"/>).</summary>
    internal sealed class Analysis
    {
        private readonly PdfAssembler _assembler;
        private readonly bool _several;
        private readonly string _parameter;
        private readonly AssemblySettings _signing;
        private readonly List<PdfAssemblyPartPlan> _plans = [];
        private readonly List<int[]> _pages = [];
        private readonly List<PartSignatures> _signatures = [];
        private readonly List<VersionNeed> _versions = [];
        private readonly List<PdfAssemblyPlan.Analyzed> _analyzed = [];
        private readonly Dictionary<PdfDocument, (PartSignatures Form, PartSignatures.Reads Reads)> _searches = new(ReferenceEqualityComparer.Instance);
        private OperationMonitor _monitor;

        /// <summary>Begins an analysis.</summary>
        /// <param name="assembler">The assembler whose options it reads the parts under.</param>
        /// <param name="monitor">Its progress and cancellation.</param>
        /// <param name="several">Whether a message names the part, there being more than one.</param>
        /// <param name="parameter">The name of the parameter a refusal names.</param>
        public Analysis(PdfAssembler assembler, OperationMonitor monitor, bool several, string parameter)
        {
            (_assembler, _monitor, _several, _parameter) = (assembler, monitor, several, parameter);
            _signing = AssemblySettings.Default with { SignedParts = assembler.SignedParts, CertifiedParts = assembler.CertifiedParts };
            _monitor.Start(PdfProgressStage.Analyzing, -1);
        }

        /// <summary>Gets how many parts were added.</summary>
        public int Count => _plans.Count;

        /// <summary>Gets how many pages the parts added give.</summary>
        public int PageCount { get; private set; }

        /// <summary>Checks that the analysis was not canceled.</summary>
        public void Check() => _monitor.Check();

        /// <summary>
        /// Reads <paramref name="part"/>, whose document is <paramref name="document"/>, and adds it after those before it; adds
        /// nothing where it throws.
        /// </summary>
        /// <param name="part">The part.</param>
        /// <param name="document">Its document.</param>
        /// <param name="owned">Whether the document was opened for the part, and is closed after it, rather than held throughout.</param>
        /// <param name="image">The image file the document was made of; null for a PDF.</param>
        public void Add(PdfAssemblyPart part, PdfDocument document, bool owned, ImageDocument? image = null)
        {
            var p = Count;
            document.ThrowIfDisposed();

            // A document held is read from here on by the write's report; one opened gives what its reading raises below.
            var diagnostics = document.Diagnostics;
            var from = owned ? 0 : diagnostics.Count;
            var suppressed = owned ? 0 : diagnostics.SuppressedCount;

            // Taken before any read: a rebuild a read sets off can add trailer keys the opening's trailer lacked.
            var file = owned ? new Opened(document, true, Image: image).File() : (PdfAssemblyPlan.Fingerprint?)null;

            if (document.IsEncrypted)
            {
                throw new PdfEncryptedException(Text($"Part {p} is encrypted: copying its pages needs the file key to write its strings and streams back, which the library cannot use yet."));
            }

            // Before the pages are listed.
            PageAssemblyWriter.Settle(document, _monitor);
            var count = document.Pages.Count;
            var pages = Select(part.Options, document, p, _parameter);

            // The backs of a pile turned over: read from the last sheet to the first.
            if (p == 1 && _assembler.Options.PageOrder is PdfDuplexPageOrder { ReverseBacks: true })
            {
                Array.Reverse(pages);
            }

            RefuseRepeated(document, pages, p, _parameter);

            // A part its signature policy refuses is refused here, before a byte is written. A document given as several
            // parts has its form searched once, and what the search of its pages reads shared by its parts; the plan
            // keeps the signatures found, not what was read.
            var (form, reads) = !owned && _searches.TryGetValue(document, out var search) ? search : (null, new PartSignatures.Reads());
            var (signatures, version) = PageAssemblyWriter.Inspect(document, pages, reads, PagesTaken.OfPart(p, _several), _signing, _monitor, form);

            if (!owned)
            {
                _ = _searches.TryAdd(document, (signatures, reads));
            }

            PageCount = checked(PageCount + pages.Length);
            _plans.Add(new PdfAssemblyPartPlan(part, count, pages.Length));
            _pages.Add(pages);
            _signatures.Add(signatures);
            _versions.Add(version);
            _analyzed.Add(owned
                ? new PdfAssemblyPlan.Analyzed(0, diagnostics.SuppressedCount, 0, [.. diagnostics], image?.Findings ?? [], file)
                : new PdfAssemblyPlan.Analyzed(from, suppressed, document.ChangeVersion, Raised: [], Findings: []));
            _monitor.Advance(PageCount);
        }

        /// <summary>Ends the analysis and gives its plan.</summary>
        /// <exception cref="ArgumentException">The options order the pages of another number of parts.</exception>
        public PdfAssemblyPlan End()
        {
            _assembler.CheckOrder(Count, _parameter);
            _monitor.End(PageCount);
            int[][] pages = [.. _pages];

            // How many pages each part gives in turn; 0 for parts that follow one another. One part in turn with itself is that part.
            var group = Count == 1 ? 0 : _assembler.Options.PageOrder switch
            {
                PdfSequentialPageOrder => 0,
                PdfCollatedPageOrder collated => collated.GroupSize,
                PdfDuplexPageOrder => 1,
            };
            return new PdfAssemblyPlan(
                [.. _plans], pages, PageCount, new PageAssemblyWriter.Prelude([.. _signatures], [.. _versions]), [.. _analyzed], _assembler.Options.ReaderOptions)
            {
                Places = group > 0 ? PageOrdering.Collate(pages, PageCount, group) : [],
                Uneven = group > 0 ? PageOrdering.Uneven(pages) : null,
            };
        }
    }

    /// <summary>Writes the document <paramref name="plan"/> makes into <paramref name="output"/>.</summary>
    /// <param name="plan">
    /// A plan <see cref="Analyze"/> made, of parts unchanged since. A file or a stream is opened again under the reader options
    /// of the assembler that analyzed it, so that the write reads the part as the analysis did.
    /// </param>
    /// <param name="output">The stream to write to, from where it stands; it is left open.</param>
    /// <param name="progress">
    /// Where the write reports how far it has gone, or null: <see cref="PdfProgressStage.Writing"/>, one unit a page copied, out
    /// of the plan's. It is called on the write's thread, in the middle of the work, and must not touch a part's document.
    /// </param>
    /// <param name="cancellationToken">Cancels the write, checked before each part is opened and each page is copied.</param>
    /// <returns>
    /// What the assembly changed beyond what was asked of it: each reference to a page not taken written as nothing, each key of
    /// a part's catalog left out, each page the file lacked written blank, each link, outline item or named destination that
    /// led to a page not taken, each named destination renamed; an entry about one part names it. Then each diagnostic the
    /// reading of a part raised, under that part — a document instance given as several parts carries its own under the
    /// first, a file or stream under each part that names it —, and the writer's, the version written raised for one. A
    /// document given as a part is read from where its diagnostics stood when
    /// <see cref="Analyze"/> took it, a file or a stream from what its analysis raised; a diagnostic a reading raises again is
    /// reported once, as many times as one reading raised it. <see cref="PdfOperationReport.SuppressedCount"/> counts what a
    /// part's reading raised past <see cref="PdfDiagnostics.Capacity"/>.
    /// </returns>
    /// <remarks>
    /// The pages follow one another in the order the plan settled (<see cref="PdfAssemblyOptions.PageOrder"/>), under a balanced page tree; the document information dictionary is the
    /// base part's (<see cref="PdfAssemblyOptions.BasePart"/>). The same parts and options write the same bytes. A part given
    /// as a file or a stream is opened twice, one such part at a time — once for the analysis of its catalog, once for the
    /// copy of its pages, and a base other than the first once more before, for the version and the cross-reference format
    /// its file decides —, and closed after each:
    /// the memory a write holds follows the heaviest part's page and the plan, not the number of parts. A document given is
    /// held throughout, as the caller keeps it. The header is written as the write opens its first part — the base where it
    /// is another —: where a write fails, <paramref name="output"/> holds what was written before the failure, which is no document.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="plan"/> or <paramref name="output"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="plan"/> is not one a <see cref="PdfAssembler"/> made; <paramref name="output"/> does not write; a part's
    /// document no longer has the pages the plan counted, or no longer gives them as the plan found them; a part's file is not
    /// the one analyzed — its length, its last <c>startxref</c> or its trailer's <c>/ID</c> differ, or an image's length, what its page says of it or where its data lies —; a document given as a part
    /// was edited since it was analyzed.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="PdfAssemblyOptions.BasePart"/> names a part past the last of <paramref name="plan"/>, or
    /// <see cref="PdfAssemblyOptions.OpenAction"/> opens at a page past the last it writes: refused before anything is read or
    /// written.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// A part's stream factory gave no stream, or, for an image, one that does not read and seek; or another operation runs on a part's document.
    /// </exception>
    /// <exception cref="ObjectDisposedException">A part's document was disposed.</exception>
    /// <exception cref="PdfFormatException">A part's file holds no object.</exception>
    /// <exception cref="PdfImageException">A part's image file changed since the analysis, and cannot become a page any more.</exception>
    /// <exception cref="PdfEncryptedException">A part's file is encrypted.</exception>
    /// <exception cref="PdfSignatureInvalidationException">
    /// A part is certified, or signed, and this assembler's policy refuses it, though the one that analyzed it took it.
    /// </exception>
    /// <exception cref="PdfWriteException">An object holds a value no file holds.</exception>
    /// <exception cref="PdfLimitExceededException">A read reached one of the reader's limits, which throw.</exception>
    /// <exception cref="IOException">A part's file cannot be read, or ended before a stream's data: it changed since.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public PdfOperationReport Write(IPdfAssemblyPlan plan, Stream output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) =>
        WriteUnder(plan, output, progress, cancellationToken);

    /// <summary>Writes the document <paramref name="plan"/> makes, that of a portfolio where <paramref name="unpacking"/> says what it asks.</summary>
    internal PdfOperationReport WriteUnder(IPdfAssemblyPlan plan, Stream output, IProgress<PdfProgress>? progress, CancellationToken cancellationToken, UnpackSettings? unpacking = null)
    {
        var own = Own(plan, output);
        var read = new Read[own.Parts.Count];
        var parts = Parts(own, read, cancellationToken);

        try
        {
            var result = PageAssemblyWriter.Write(parts, output, Options.SaveOptions, new OperationMonitor(progress, cancellationToken), Settings(own) with { Unpacking = unpacking }, prelude: own.Prelude, places: own.Places);
            return Report(result, read, own);
        }
        catch (ArgumentException exception) when (exception.ParamName == "indexes")
        {
            throw Unfound(exception);
        }
    }

    /// <inheritdoc cref="Write(IPdfAssemblyPlan, Stream, IProgress{PdfProgress}?, CancellationToken)"/>
    /// <summary>
    /// Writes the document <paramref name="plan"/> makes into <paramref name="output"/> as <see cref="Write(IPdfAssemblyPlan, Stream, IProgress{PdfProgress}?, CancellationToken)"/> does, the same
    /// bytes, giving them to the stream through its asynchronous writes: between pages, and between the pieces of a stream's
    /// data. Opening and reading the parts stays synchronous.
    /// </summary>
    /// <returns>The task of the write, whose result is <see cref="Write(IPdfAssemblyPlan, Stream, IProgress{PdfProgress}?, CancellationToken)"/>'s report; it fails as <see cref="Write(IPdfAssemblyPlan, Stream, IProgress{PdfProgress}?, CancellationToken)"/> throws.</returns>
    public ValueTask<PdfOperationReport> WriteAsync(IPdfAssemblyPlan plan, Stream output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) =>
        WriteUnderAsync(plan, output, progress, cancellationToken);

    /// <summary>Writes the document <paramref name="plan"/> makes as <see cref="WriteUnder"/> does, asynchronously.</summary>
    internal ValueTask<PdfOperationReport> WriteUnderAsync(IPdfAssemblyPlan plan, Stream output, IProgress<PdfProgress>? progress, CancellationToken cancellationToken, UnpackSettings? unpacking = null)
    {
        // Refused at the call, not when the task is awaited.
        var own = Own(plan, output);
        var read = new Read[own.Parts.Count];
        var parts = Parts(own, read, cancellationToken);
        return Written(PageAssemblyWriter.WriteAsync(parts, output, Options.SaveOptions, new OperationMonitor(progress, cancellationToken), Settings(own) with { Unpacking = unpacking }, own.Prelude, own.Places, cancellationToken), read, own);
    }

    /// <summary>
    /// Gives <paramref name="plan"/> as this assembler made it, refusing what no write takes — a base part the plan does not
    /// have, an open action at a page it does not write among them — before anything is read or written.
    /// </summary>
    private PdfAssemblyPlan Own(IPdfAssemblyPlan plan, Stream output)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(output);

        var own = plan as PdfAssemblyPlan
            ?? throw new ArgumentException("The plan is not one a PdfAssembler made: give the plan Analyze returned.", nameof(plan));

        if (Options.BasePart >= own.Parts.Count)
        {
            throw new ArgumentOutOfRangeException(
                nameof(plan),
                Text($"PdfAssemblyOptions.BasePart is part {Options.BasePart}, counted from 0, and the plan has {own.Parts.Count} part{(own.Parts.Count == 1 ? "" : "s")}: name a part the plan has."));
        }

        if (Options.OpenAction?.Destination is { } opened && (int)opened.Page >= own.PageCount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(plan),
                Text($"PdfAssemblyOptions.OpenAction opens at page {opened.Page}, counted from 0, and the plan writes {own.PageCount} pages: give a page the document written has."));
        }

        return Options.Outline?.Fault(own.PageCount) is { } fault
            ? throw new ArgumentOutOfRangeException(nameof(plan), Text($"PdfAssemblyOptions.Outline cannot be written with the plan. {fault}"))
            : own;
    }

    /// <summary>Awaits the asynchronous write and gives its report, as <see cref="Write(IPdfAssemblyPlan, Stream, IProgress{PdfProgress}?, CancellationToken)"/> does.</summary>
    private static async ValueTask<PdfOperationReport> Written(ValueTask<PdfSaveResult> writing, Read[] read, PdfAssemblyPlan own)
    {
        try
        {
            return Report(await writing.ConfigureAwait(false), read, own);
        }
        catch (ArgumentException exception) when (exception.ParamName == "indexes")
        {
            throw Unfound(exception);
        }
    }

    /// <summary>
    /// The refusal of a plan whose part no longer gives the pages it found: they are checked again against the trees as the
    /// settled indexes give them, and a part read differently since its analysis is the plan's fault, not the writer's.
    /// </summary>
    /// <param name="exception">The writer's refusal.</param>
    /// <param name="plan">The name of the parameter the refusal names, the plan of the write.</param>
    private static ArgumentException Unfound(ArgumentException exception, string plan = "plan") =>
        new(Text($"A part no longer gives the pages the plan found: {exception.Message}"), plan, exception);

    /// <summary>
    /// Gives the writer the parts of <paramref name="own"/>: a document held throughout, a file or a stream opened again for
    /// each pass, what each reading raises kept in <paramref name="read"/>.
    /// </summary>
    private static PageAssemblyWriter.Part[] Parts(PdfAssemblyPlan own, Read[] read, CancellationToken cancellationToken)
    {
        const string plan = nameof(plan);
        var parts = new PageAssemblyWriter.Part[own.Parts.Count];
        var files = new Dictionary<string, int>(StringComparer.Ordinal);
        var streams = new Dictionary<Delegate, int>(ReferenceEqualityComparer.Instance);

        for (var p = 0; p < parts.Length; p++)
        {
            var expected = own.Parts[p];
            var options = expected.Part.Options;
            var index = p;
            read[p] = new Read();

            if (expected.Part.Source is IPdfDocument given)
            {
                // A document given is held throughout, read from where its diagnostics stand: given as several parts, once.
                var document = PdfDocument.Of(given, "parts");
                document.ThrowIfDisposed();
                Count(document, expected, p, plan);

                Unedited(document, own.Read[p], p, plan);

                var first = Array.FindIndex(read, 0, p, other => ReferenceEquals(other.Held, document)) < 0;
                read[p].Held = document;
                read[p].From = first ? own.Read[p].From : -1;
                read[p].SuppressedFrom = own.Read[p].Suppressed;
                parts[p] = new PageAssemblyWriter.Part(document, own.Pages[p], options.Title, Placement(options));
            }
            else
            {
                // A file or a stream is opened again for each pass, and closed after it: one such part open at a time. The same
                // file, or the same factory, given as several parts is one document, which the merges read once. An image is
                // its own: the document around it has nothing for them to share, and the copy writes its data once.
                var origin = expected.Part.Source switch
                {
                    PdfFilePath file => Origin(files, System.IO.Path.GetFullPath(file.Path), p),
                    PdfStreamFactory stream => Origin(streams, stream.Open, p),
                    PdfImagePart or IPdfDocument => p,
                    null => throw Sourceless(),
                };
                // Its readings raise what the first part's do: they are kept with them, and reported once, under that part.
                var analyzed = own.Read[p];
                read[p] = read[origin];
                read[p].Keep(analyzed.Raised, analyzed.Suppressed);
                parts[p] = PageAssemblyWriter.Part.Reopened(() => Reopen(expected, analyzed, own.ReaderOptions, index, read[index], plan, cancellationToken), own.Pages[p], options.Title, Placement(options), origin);
            }
        }

        return parts;
    }

    /// <summary>Gives the first part that named <paramref name="source"/>: <paramref name="part"/> where none did before it.</summary>
    private static int Origin<T>(Dictionary<T, int> seen, T source, int part)
        where T : notnull =>
        seen.TryAdd(source, part) ? part : seen[source];

    /// <summary>
    /// Opens part <paramref name="index"/> again for one pass of the write, checked against the plan, its diagnostics kept in
    /// <paramref name="read"/> when it is closed.
    /// </summary>
    private static PageAssemblyWriter.PartLease Reopen(PdfAssemblyPartPlan expected, PdfAssemblyPlan.Analyzed analyzed, PdfReaderOptions options, int index, Read read, string parameter, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var opened = Open(expected.Part, options, index, cancellationToken, again: true);

        try
        {
            if (opened.File() != analyzed.File)
            {
                throw new ArgumentException(
                    Text($"Part {index}'s file is not the one analyzed: its length, its last startxref or its /ID differ. Analyze the parts again."),
                    parameter);
            }

            // As the analysis did before it counted them.
            PageAssemblyWriter.Settle(opened.Document, new OperationMonitor(cancellationToken));
            Count(opened.Document, expected, index, parameter);
        }
        catch
        {
            opened.Dispose();
            throw;
        }

        return new PageAssemblyWriter.PartLease(opened.Document, new Closing(opened, read));
    }

    /// <summary>Refuses a document held whose edits changed since the analysis: what it found of the document may no longer hold.</summary>
    private static void Unedited(PdfDocument document, PdfAssemblyPlan.Analyzed analyzed, int index, string parameter)
    {
        if (document.ChangeVersion != analyzed.ChangeVersion)
        {
            throw new ArgumentException(Text($"Part {index}'s document was edited since it was analyzed. Analyze the parts again."), parameter);
        }
    }

    /// <summary>Refuses a part whose document no longer has the pages the plan counted.</summary>
    private static void Count(PdfDocument document, PdfAssemblyPartPlan expected, int index, string parameter)
    {
        if (document.Pages.Count != expected.SourcePageCount)
        {
            throw new ArgumentException(
                Text($"Part {index} has {document.Pages.Count} pages, and the plan counted {expected.SourcePageCount}: the part changed since it was analyzed. Analyze the parts again."),
                parameter);
        }
    }

    /// <summary>
    /// Gives the writer's report, what the pages made of images report before it, with the diagnostics the reading of each part raised during the write, under the part — the
    /// first of those that give the same document —, then the writer's own, and what each did not keep.
    /// </summary>
    private static PdfOperationReport Report(PdfSaveResult result, Read[] read, PdfAssemblyPlan own)
    {
        var diagnostics = new List<PdfOperationDiagnostic>();
        var suppressed = result.Diagnostics.SuppressedCount;
        var reported = new HashSet<Read>(ReferenceEqualityComparer.Instance);

        for (var p = 0; p < read.Length; p++)
        {
            var part = read[p];

            // The same file or stream given as several parts shares one record, reported under the first of them.
            if (!reported.Add(part))
            {
                continue;
            }

            suppressed += part.Suppressed;

            if (part.Held is { } document && part.From >= 0)
            {
                var raised = document.Diagnostics;
                suppressed += raised.SuppressedCount - part.SuppressedFrom;

                for (var i = part.From; i < raised.Count; i++)
                {
                    diagnostics.Add(new PdfOperationDiagnostic(raised[i], p));
                }
            }

            foreach (var diagnostic in part.Raised)
            {
                diagnostics.Add(new PdfOperationDiagnostic(diagnostic, p));
            }
        }

        foreach (var diagnostic in result.Diagnostics)
        {
            diagnostics.Add(new PdfOperationDiagnostic(diagnostic));
        }

        PdfOperationEntry[] uneven = own.Uneven is { } entry ? [entry] : [];
        return new PdfOperationReport([.. uneven, .. Images(own), .. result.Report.Entries], diagnostics, suppressed);
    }

    /// <summary>
    /// Gives an entry for each finding on a frame <paramref name="plan"/> takes of an image, at its page in the document
    /// written, and for each on the whole file, at the first page taken of it.
    /// </summary>
    private static List<PdfOperationEntry> Images(PdfAssemblyPlan plan)
    {
        var entries = new List<PdfOperationEntry>();
        var start = 0;

        for (var p = 0; p < plan.Pages.Length; p++)
        {
            var pages = plan.Pages[p];

            if (plan.Read[p].Findings is { Count: > 0 } findings)
            {
                var written = new Dictionary<int, int>(pages.Length, SeededComparer.Instance);

                for (var i = 0; i < pages.Length; i++)
                {
                    _ = written.TryAdd(pages[i], Place(start + i));
                }

                foreach (var finding in findings)
                {
                    var page = Place(start);

                    if (finding.Frame is not { } frame || written.TryGetValue(frame, out page))
                    {
                        entries.Add(new PdfOperationEntry(finding.Code, finding.Message, (PdfPageIndex)page, Part: p));
                    }
                }
            }

            start += pages.Length;
        }

        return entries;

        int Place(int taken) => plan.Places is { Length: > 0 } places ? places[taken] : taken;
    }

    /// <summary>Gives where a part's outline goes: one with no title to nest under keeps its outline at the top level.</summary>
    internal static PdfOutlinePlacement Placement(PdfAssemblyPartOptions options) =>
        options.Outline == PdfOutlinePlacement.Nest && string.IsNullOrEmpty(options.Title) ? PdfOutlinePlacement.Keep : options.Outline;

    /// <summary>Gives the policies of the catalog's merges under <see cref="Options"/> and the options of each part of <paramref name="plan"/>.</summary>
    internal AssemblySettings Settings(IPdfAssemblyPlan plan)
    {
        var prefixes = new string[plan.Parts.Count];
        var groups = new string?[plan.Parts.Count];
        var names = new IReadOnlyList<string>[plan.Parts.Count];

        for (var p = 0; p < prefixes.Length; p++)
        {
            var options = plan.Parts[p].Part.Options;
            prefixes[p] = options.LabelPrefix ?? string.Empty;
            groups[p] = options.FieldGroupName;
            names[p] = plan.Parts[p].Part.Source is PdfFilePath file ? [file.Path, .. options.Names] : options.Names;
        }

        return new AssemblySettings
        {
            Pruning = Options.SaveOptions.PruneResources ? ResourcePruning.Partial : ResourcePruning.None,
            PageLabels = Options.PageLabels,
            PageLabelPrefixes = prefixes,
            Structure = Options.Structure,
            FieldCollision = Options.FieldCollisions,
            FieldGroupNames = groups,
            ViewerPreferences = Options.ViewerPreferences,
            PageMode = Options.PageMode,
            PageLayout = Options.PageLayout,
            OpenAction = Options.OpenAction,
            Outline = Options.Outline,
            PieceLinks = Options.PieceLinks switch
            {
                PdfInternalPieceLinks links => (links, names),
                PdfUntouchedPieceLinks => null,
            },
            Information = Options.Information,
            Metadata = _metadata is null ? null : (_metadata, Options.Metadata),
            BasePart = Options.BasePart,
            Deduplicate = Options.Deduplicate,
            SignedParts = SignedParts,
            CertifiedParts = CertifiedParts,
        };
    }

    /// <summary>Gets the policy for certified parts: <see cref="PdfCertifiedPartPolicy.Insist"/> where the save may invalidate signatures.</summary>
    private PdfCertifiedPartPolicy CertifiedParts =>
        AssemblySettings.CertifiedPart(Options.SaveOptions, Options.CertifiedParts);

    /// <summary>Gets the policy for signed parts: <see cref="PdfSignedPartPolicy.Refuse"/> where the save refuses signed documents.</summary>
    private PdfSignedPartPolicy SignedParts =>
        AssemblySettings.SignedPart(Options.SaveOptions, Options.SignedParts);

    /// <summary>What a caller whose part names a page twice can do.</summary>
    private const string PartAdvice = "Give the document as two parts instead";

    /// <summary>Gives the pages of <paramref name="document"/> a part of <paramref name="options"/> takes, in order.</summary>
    internal static int[] Select(PdfAssemblyPartOptions options, PdfDocument document, int part, string parameter, string advice = PartAdvice)
    {
        if (options.Pages is not { } selection)
        {
            var all = new int[document.Pages.Count];

            for (var i = 0; i < all.Length; i++)
            {
                all[i] = i;
            }

            return all.Length > 0 ? all : throw new ArgumentException(Text($"Part {part} takes no page: its document has none."), parameter);
        }

        var pages = selection.Resolve(document, Text($"Part {part}"), parameter, out var repeated);

        if (repeated is { } page)
        {
            throw new ArgumentException(
                Text($"Part {part} names page {page + 1} twice: a page taken twice from one part would share its content with itself. {advice}."),
                parameter);
        }

        return pages.Length > 0 ? pages : throw new ArgumentException(Text($"Part {part} takes no page: its selection, {selection}, names none of its document's."), parameter);
    }

    /// <summary>
    /// Refuses <paramref name="pages"/> where they take one page object twice, which a tree that lists it twice gives two indexes:
    /// copied once each, the two would share their content.
    /// </summary>
    internal static void RefuseRepeated(PdfDocument document, int[] pages, int part, string parameter, string advice = PartAdvice)
    {
        var list = document.Pages.Listed();
        var objects = new HashSet<PdfObjectId>();

        foreach (var page in pages)
        {
            if (list[page].Id is { Number: > 0 } id && !objects.Add(id))
            {
                throw new ArgumentException(
                    Text($"Part {part} takes page {page + 1}, a page object its tree lists twice, taken already under another index: copied twice from one part, it would share its content with itself. {advice}."),
                    parameter);
            }
        }
    }

    /// <summary>Gives the document part <paramref name="index"/> reads, opening it where the part names a file, a stream or an image.</summary>
    private static Opened Open(PdfAssemblyPart part, PdfReaderOptions options, int index, CancellationToken cancellationToken, bool again = false)
    {
        switch (part.Source)
        {
            case PdfFilePath file:
                return new Opened(new PdfReader(options).Open(file.Path, cancellationToken: cancellationToken), true);

            case PdfStreamFactory { OpenSource: { } source }:
                return new Opened(new PdfReader(options).Open(source(), ownsSource: true, cancellationToken: cancellationToken), true);

            case PdfStreamFactory streams:
                var stream = streams.Open() ?? throw new InvalidOperationException("A part's stream factory gave no stream.");

                try
                {
                    return new Opened(new PdfReader(options).Open(stream, cancellationToken: cancellationToken), true, stream);
                }
                catch
                {
                    stream.Dispose();
                    throw;
                }

            case PdfImagePart from:
                try
                {
                    var image = ImageDocument.Open(from.Source, from.Options, options.Limits, cancellationToken, check: !again);
                    return new Opened(image.Document, true, Image: image);
                }
                catch (PdfImageException exception)
                {
                    throw new PdfImageException(exception.Fault, Text($"Part {index} cannot become a page: {exception.Message}"), exception);
                }

            case IPdfDocument document:
                var held = PdfDocument.Of(document, "parts");
                held.ThrowIfMarked();
                return new Opened(held, false);

            case null:
                throw Sourceless();
        }
    }

    private static UnreachableException Sourceless() => new("A source that names nothing is refused where it is taken.");

    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    /// <summary>A part's document, with what the assembler opened for it, which it disposes: the document, then its stream.</summary>
    private readonly record struct Opened(PdfDocument Document, bool Owned, Stream? Stream = null, ImageDocument? Image = null) : IDisposable
    {
        /// <summary>Gives what identifies the bytes read: for an image, what was read of its headers, which the document around it has no <c>/ID</c> for.</summary>
        public PdfAssemblyPlan.Fingerprint File()
        {
            var file = PdfAssemblyPlan.Fingerprint.Of(Document);
            return Image is { } image ? file with { Id = image.Identity } : file;
        }

        public void Dispose()
        {
            try
            {
                if (Owned)
                {
                    Document.Dispose();
                }
            }
            finally
            {
                Stream?.Dispose();
            }
        }
    }

    /// <summary>
    /// What the write read of one part: the document held throughout and where its diagnostics stood — -1 where an earlier
    /// part gives the same document —, or what its analysis and each pass that opened it again raised.
    /// </summary>
    private sealed class Read
    {
        private readonly Dictionary<PdfDiagnostic, int> _kept = [];

        public PdfDocument? Held { get; set; }

        public int From { get; set; }

        public int SuppressedFrom { get; set; }

        public List<PdfDiagnostic> Raised { get; } = [];

        public int Suppressed { get; private set; }

        /// <summary>
        /// Keeps what one reading of the part raised, but what an earlier one raised alike, as many times as it did: opening it
        /// again repairs it again, and one reading raising a diagnostic twice met its cause twice.
        /// </summary>
        public void Keep(IEnumerable<PdfDiagnostic> raised, int suppressed)
        {
            var met = new Dictionary<PdfDiagnostic, int>();

            foreach (var diagnostic in raised)
            {
                var times = met[diagnostic] = met.GetValueOrDefault(diagnostic) + 1;

                if (times > _kept.GetValueOrDefault(diagnostic))
                {
                    _kept[diagnostic] = times;
                    Raised.Add(diagnostic);
                }
            }

            Suppressed = Math.Max(Suppressed, suppressed);
        }
    }

    /// <summary>Closes a part opened again, its diagnostics kept first.</summary>
    private sealed class Closing(Opened opened, Read read) : IDisposable
    {
        public void Dispose()
        {
            try
            {
                read.Keep(opened.Document.Diagnostics, opened.Document.Diagnostics.SuppressedCount);
            }
            finally
            {
                opened.Dispose();
            }
        }
    }
}
