using System.Globalization;
using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Lays the pages of a document on the sheets of another under the options it was built with (M09, ADR 74): <see cref="Analyze"/> says
/// what each sheet holds, <see cref="Write"/> writes them and reports what they lost.
/// </summary>
/// <remarks>
/// An imposer holds no state beyond its options, so one instance serves any number of threads and can be registered as a
/// singleton. The <see cref="PdfDocument"/> it imposes, on the other hand, belongs to one thread at a time.
/// </remarks>
public sealed class PdfImposer : IPdfImposer
{
    /// <summary>The least side a page is measured by, in points: one whose box shrinks to nothing as readers hold numbers has one still.</summary>
    private const double LeastSide = 1e-6;

    /// <summary>Initializes an imposer.</summary>
    /// <param name="options">How the pages are laid and the sheets written; <see cref="PdfImpositionOptions.Default"/> when null.</param>
    // A null or a new() converts to a callback too: the options come first, so that a call that gives either stays one.
    [OverloadResolutionPriority(1)]
    public PdfImposer(PdfImpositionOptions? options = null) => Options = options ?? PdfImpositionOptions.Default;

    /// <summary>Initializes an imposer with the options <paramref name="configure"/> builds.</summary>
    /// <param name="configure">Sets how the pages are laid and the sheets written, from <see cref="PdfImpositionOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfImposer(Action<PdfImpositionOptionsBuilder> configure)
        : this(PdfImpositionOptionsBuilder.Apply(PdfImpositionOptions.Default, configure))
    {
    }

    /// <inheritdoc/>
    public PdfImpositionOptions Options { get; }

    /// <summary>Lays the pages of <paramref name="document"/> on sheets; writes nothing.</summary>
    /// <param name="document">The document, one <see cref="PdfReader"/> opened, which the caller keeps open until the plan is written.</param>
    /// <param name="progress">
    /// Where the analysis reports how far it has gone, or null: <see cref="PdfProgressStage.Analyzing"/>, one unit a page. It is
    /// called on the analysis's thread, in the middle of the work, and must not touch the document.
    /// </param>
    /// <param name="cancellationToken">Cancels the analysis, checked before each page and each sheet.</param>
    /// <returns>The plan.</returns>
    /// <remarks>A page is laid as a reader shows it: its crop box alone, turned as its <c>/Rotate</c> asks, in points whatever its user unit.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="document"/> is not one <see cref="PdfReader"/> opened, or has no page; or the margins and the space between cells of
    /// <see cref="Options"/> leave no room for its pages.
    /// </exception>
    /// <exception cref="ObjectDisposedException"><paramref name="document"/> was disposed.</exception>
    /// <exception cref="PdfEncryptedException"><paramref name="document"/> is encrypted.</exception>
    /// <exception cref="PdfSignatureInvalidationException">
    /// The document is certified, and <see cref="PdfSaveOptions.Signatures"/> of <see cref="PdfImpositionOptions.SaveOptions"/> is not
    /// <see cref="PdfSignaturePolicy.AllowInvalidatingSignatures"/>; or it is signed, and that is <see cref="PdfSignaturePolicy.RefuseSignedDocuments"/>.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">A read reached one of the reader's limits, which throw; or one cut a read of the document's signatures.</exception>
    /// <exception cref="IOException">The document could not be read.</exception>
    /// <exception cref="InvalidOperationException">
    /// Another operation runs on the document; or marks were put on its pages (<see cref="IPdfStamper"/>), or their content was moved
    /// (<see cref="IPdfPageGeometry.FitTo"/>, <see cref="IPdfPageGeometry.MoveOriginToZero"/>,
    /// <see cref="IPdfPageGeometry.FoldUserUnit"/>, <see cref="IPdfPageGeometry.FlattenRotation"/>), saved since or not: open the
    /// file saved in its place.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public IPdfImpositionPlan Analyze(IPdfDocument document, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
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

        // Before the pages are listed.
        PageAssemblyWriter.Settle(source, monitor);
        var count = source.Pages.Count;

        if (count == 0)
        {
            throw new ArgumentException("The document has no page: a sheet is made of one at least.", nameof(document));
        }

        // A certified document is refused here, before a byte is written.
        var (signatures, version) = PageAssemblyWriter.Inspect(source, Every(count), new PartSignatures.Reads(), PagesTaken.OfTheDocument, Settings(), monitor);
        var measured = new (ContentMatrix Matrix, double Width, double Height)[count];

        for (var i = 0; i < count; i++)
        {
            monitor.Advance(i);
            var page = source.Pages[(PdfPageIndex)i];
            var matrix = ContentMatrix.OfPage(page);
            var shown = matrix.Apply(page.CropBox);
            measured[i] = (matrix, Math.Max(shown.Width, LeastSide), Math.Max(shown.Height, LeastSide));
        }

        var pages = SheetLayout.Lay(measured, Options, source.ViewerPreferences.Direction == PdfReadingDirection.RightToLeft, monitor.Check);
        monitor.End(count);
        return new PdfImpositionPlan(source, pages, new PageAssemblyWriter.Prelude([signatures], [version]), new PdfOperationReport(Padded(pages, count)))
        {
            DiagnosticsFrom = diagnosticsFrom,
            SuppressedFrom = suppressedFrom,
        };
    }

    /// <summary>Writes the sheets of <paramref name="plan"/> into <paramref name="output"/>.</summary>
    /// <param name="plan">A plan <see cref="Analyze"/> made, of a document still open and unchanged since.</param>
    /// <param name="output">The stream to write to, from where it stands; it is left open.</param>
    /// <param name="progress">
    /// Where the write reports how far it has gone, or null: <see cref="PdfProgressStage.Writing"/>, one unit a page laid. It is
    /// called on the write's thread, in the middle of the work, and must not touch the document.
    /// </param>
    /// <param name="cancellationToken">Cancels the write, checked before each page.</param>
    /// <returns>
    /// What the sheets lost of the document, and what was done to its pages' content; then the diagnostics its reading raised since the
    /// analysis began, and the writer's.
    /// </returns>
    /// <remarks>
    /// <para>
    /// Each page is drawn as a form XObject, its content as the file encodes it where it is one stream. Its links are carried to
    /// where it lies; its bookmarks, named destinations and links to its pages lead there. Its other annotations are left out
    /// (<see cref="PdfOperationCode.ImposedAnnotationsDropped"/>) unless they are drawn (<see cref="PdfImpositionOptions.FlattenAnnotations"/>), as are the document's form, page labels, article threads and logical structure
    /// (<see cref="PdfOperationCode.ImposedStructureDropped"/>), with its claim of PDF/UA, or of a PDF/A part at level A. What a page asks of a viewer that turns pages goes too, unreported: its actions,
    /// its transition and how long it shows, its viewports and its applications' private data, and its trim, bleed and art boxes; and so does the side
    /// the document asks to be printed on. What else its catalog holds is carried as an extraction of every page
    /// carries it.
    /// </para>
    /// <para>
    /// The memory a write holds follows the heaviest page. Where a write fails, <paramref name="output"/> holds what was written
    /// before the failure, which is no document.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="plan"/> or <paramref name="output"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="plan"/> is not one a <see cref="PdfImposer"/> made; its document was edited since; or <paramref name="output"/> does
    /// not write.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="InvalidOperationException">Another operation runs on the document.</exception>
    /// <exception cref="PdfSignatureInvalidationException">
    /// The document is certified, and this imposer's options refuse it, though those of the one that analyzed it took it.
    /// </exception>
    /// <exception cref="PdfWriteException">An object holds a value no file holds.</exception>
    /// <exception cref="PdfLimitExceededException">
    /// A page's content passes a limit of the reader, joined or checked, whether limits throw or not; or a read reached another, which throw.
    /// </exception>
    /// <exception cref="IOException">The output cannot be written, or the document's file ended before a stream's data.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public PdfOperationReport Write(IPdfImpositionPlan plan, Stream output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        var own = Own(plan, output);
        return Report(PageAssemblyWriter.Write(Parts(own), output, Options.SaveOptions, new OperationMonitor(progress, cancellationToken), Settings(own.Pages), prelude: own.Prelude), own);
    }

    /// <inheritdoc cref="Write"/>
    /// <summary>
    /// Writes the sheets of <paramref name="plan"/> into <paramref name="output"/> as <see cref="Write"/> does, the same bytes,
    /// through asynchronous writes. Reading the document stays synchronous.
    /// </summary>
    /// <returns>The task of the write, whose result is <see cref="Write"/>'s; it fails as <see cref="Write"/> throws.</returns>
    public ValueTask<PdfOperationReport> WriteAsync(IPdfImpositionPlan plan, Stream output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        // Refused at the call, not when the task is awaited.
        var own = Own(plan, output);
        return Written(
            PageAssemblyWriter.WriteAsync(Parts(own), output, Options.SaveOptions, new OperationMonitor(progress, cancellationToken), Settings(own.Pages), own.Prelude, [], cancellationToken),
            own);
    }

    private static async ValueTask<PdfOperationReport> Written(ValueTask<PdfSaveResult> writing, PdfImpositionPlan own) =>
        Report(await writing.ConfigureAwait(false), own);

    /// <summary>Gives <paramref name="plan"/> as an imposer made it, refusing one whose document changed since.</summary>
    private static PdfImpositionPlan Own(IPdfImpositionPlan plan, Stream output)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(output);

        var own = plan as PdfImpositionPlan
            ?? throw new ArgumentException("The plan is not one a PdfImposer made: give the plan Analyze returned.", nameof(plan));
        own.Document.ThrowIfDisposed();

        return own.ChangeVersion == own.Document.ChangeVersion
            ? own
            : throw new ArgumentException("The document was edited since it was analyzed. Analyze it again.", nameof(plan));
    }

    private static PageAssemblyWriter.Part[] Parts(PdfImpositionPlan own) => [new(own.Document, Every(own.Pages.SheetOf.Length))];

    private static int[] Every(int count)
    {
        var pages = new int[count];

        for (var i = 0; i < count; i++)
        {
            pages[i] = i;
        }

        return pages;
    }

    /// <summary>Says how many blank pages a booklet needed; nothing where the layout needs none.</summary>
    private List<PdfOperationEntry> Padded(ImposedPages pages, int count)
    {
        var blanks = (pages.Sheets.Count * 2) - count;
        return Options.Layout is PdfBookletLayout && blanks > 0
            ? [new PdfOperationEntry(
                PdfOperationCode.BookletPadded,
                string.Create(CultureInfo.InvariantCulture, $"The booklet has {CountText.Of(blanks, "blank page", "blank pages")} after the last: folded, it has a multiple of four."))]
            : [];
    }

    private static PdfOperationReport Report(PdfSaveResult written, PdfImpositionPlan own)
    {
        var raised = own.Document.Diagnostics;
        var diagnostics = new List<PdfOperationDiagnostic>();

        for (var i = own.DiagnosticsFrom; i < raised.Count; i++)
        {
            diagnostics.Add(new PdfOperationDiagnostic(raised[i]));
        }

        foreach (var diagnostic in written.Diagnostics)
        {
            diagnostics.Add(new PdfOperationDiagnostic(diagnostic));
        }

        return new PdfOperationReport(
            [.. own.Report.Entries, .. written.Report.Entries], diagnostics, written.Diagnostics.SuppressedCount + raised.SuppressedCount - own.SuppressedFrom);
    }

    private AssemblySettings Settings(ImposedPages? sheets = null) =>
        AssemblySettings.For(Options.SaveOptions) with { Structure = PdfStructurePolicy.Drop, Sheets = sheets };
}
