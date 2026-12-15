using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Makes one document of several under the options it was built with (M06, ADR 63): <see cref="Analyze"/> reads every part
/// and plans their assembly; <see cref="Write"/> writes the document the plan makes and reports what it changed beyond what was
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
    public PdfAssembler(PdfAssemblyOptions? options = null) => Options = options ?? PdfAssemblyOptions.Default;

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
    /// Each part given as a file or a stream is opened, read and closed before the next is opened. The parts and the pages they
    /// name are counted from 0 in the messages of the exceptions.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="parts"/> is null, or holds a null part.</exception>
    /// <exception cref="ArgumentException">
    /// No part is given; a part takes no page — its document has none —, names one page twice, or takes a page object its page
    /// tree lists twice; a part's document is not one <see cref="PdfReader"/> opened.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">A part names a page its document does not have.</exception>
    /// <exception cref="InvalidOperationException">A part's stream factory gave no stream.</exception>
    /// <exception cref="OverflowException">The parts take more than <see cref="int.MaxValue"/> pages in all.</exception>
    /// <exception cref="ObjectDisposedException">A part's document was disposed.</exception>
    /// <exception cref="PdfFormatException">A part's file holds no object.</exception>
    /// <exception cref="PdfEncryptedException">A part's document is encrypted.</exception>
    /// <exception cref="PdfLimitExceededException">A read reached one of the reader's limits, which throw.</exception>
    /// <exception cref="IOException">A part's file cannot be read.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public IPdfAssemblyPlan Analyze(IReadOnlyList<PdfAssemblyPart> parts, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(parts);

        if (parts.Count == 0)
        {
            throw new ArgumentException("No part is given: an assembly takes one part at least.", nameof(parts));
        }

        var monitor = new OperationMonitor(progress, cancellationToken);
        monitor.Start(PdfProgressStage.Analyzing, -1);
        var plans = new PdfAssemblyPartPlan[parts.Count];
        var pages = new int[parts.Count][];
        var total = 0;

        for (var p = 0; p < parts.Count; p++)
        {
            var part = parts[p] ?? throw new ArgumentNullException(nameof(parts), Text($"Part {p} is null."));
            monitor.Check();
            var opened = Open(part, cancellationToken);

            try
            {
                var document = opened.Document;
                document.ThrowIfDisposed();

                if (document.IsEncrypted)
                {
                    throw new PdfEncryptedException(Text($"Part {p} is encrypted: copying its pages needs the file key to write its strings and streams back, which the library cannot use yet."));
                }

                var count = document.Pages.Count;
                pages[p] = Select(part.Options.Pages, count, p, nameof(parts));
                Distinct(document, pages[p], p, nameof(parts));
                plans[p] = new PdfAssemblyPartPlan(part, count, pages[p].Length);
                total = checked(total + pages[p].Length);
                monitor.Advance(total);
            }
            finally
            {
                opened.Dispose();
            }
        }

        monitor.End(total);
        return new PdfAssemblyPlan(plans, pages, total);
    }

    /// <summary>Writes the document <paramref name="plan"/> makes into <paramref name="output"/>.</summary>
    /// <param name="plan">A plan <see cref="Analyze"/> made, of parts unchanged since.</param>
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
    /// reading of a part raised during the write, under that part where there are several — a document given as a part is
    /// read from where its diagnostics stood, and one given as several parts carries its own under the first —, and the
    /// writer's, the version written raised for one.
    /// </returns>
    /// <remarks>
    /// The pages follow one another in the plan's order, under a balanced page tree; the document information dictionary is the
    /// first part's. The same parts and options write the same bytes. The parts given as files or streams are open for the
    /// whole of the write — a part given as a stream held in memory meanwhile (<see cref="PdfAssemblyPart.FromStream"/>) —,
    /// one handle each.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="plan"/> or <paramref name="output"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="plan"/> is not one a <see cref="PdfAssembler"/> made; <paramref name="output"/> does not write; a part's
    /// document no longer has the pages the plan counted, or no longer gives them as the plan found them.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// A part's stream factory gave no stream; or another operation runs on a part's document.
    /// </exception>
    /// <exception cref="ObjectDisposedException">A part's document was disposed.</exception>
    /// <exception cref="PdfFormatException">A part's file holds no object.</exception>
    /// <exception cref="PdfEncryptedException">A part's file is encrypted.</exception>
    /// <exception cref="PdfWriteException">An object holds a value no file holds.</exception>
    /// <exception cref="PdfLimitExceededException">A read reached one of the reader's limits, which throw.</exception>
    /// <exception cref="IOException">A part's file cannot be read, or ended before a stream's data: it changed since.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public PdfOperationReport Write(IPdfAssemblyPlan plan, Stream output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(output);

        if (plan is not PdfAssemblyPlan own)
        {
            throw new ArgumentException("The plan is not one a PdfAssembler made: give the plan Analyze returned.", nameof(plan));
        }

        var parts = new PageAssemblyWriter.Part[own.Parts.Count];
        var opened = new List<Opened>(parts.Length);

        // Each document's diagnostics from where they stood when the write took it: a document given as several parts is read once.
        var read = new List<(PdfDocument Document, int From, int Part)>(parts.Length);

        try
        {
            for (var p = 0; p < parts.Length; p++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var expected = own.Parts[p];
                var part = Open(expected.Part, cancellationToken);
                opened.Add(part);
                var document = part.Document;
                document.ThrowIfDisposed();

                if (document.Pages.Count != expected.SourcePageCount)
                {
                    throw new ArgumentException(
                        Text($"Part {p} has {document.Pages.Count} pages, and the plan counted {expected.SourcePageCount}: the part changed since it was analyzed. Analyze the parts again."),
                        nameof(plan));
                }

                var options = expected.Part.Options;
                parts[p] = new PageAssemblyWriter.Part(document, own.Pages[p], options.Title, Placement(options));

                if (!read.Exists(taken => ReferenceEquals(taken.Document, document)))
                {
                    read.Add((document, part.From, p));
                }
            }

            try
            {
                var result = PageAssemblyWriter.Write(parts, output, Options.SaveOptions, new OperationMonitor(progress, cancellationToken), Settings(own));
                return Report(result, read, parts.Length > 1);
            }
            catch (ArgumentException exception) when (exception.ParamName == "indexes")
            {
                // The pages are checked again against the trees as the settled indexes give them: a part read differently
                // since its analysis is the plan's fault, not the writer's.
                throw new ArgumentException(Text($"A part no longer gives the pages the plan found: {exception.Message}"), nameof(plan), exception);
            }
        }
        finally
        {
            Dispose(opened, 0);
        }
    }

    /// <summary>
    /// Gives the writer's report with the diagnostics the reading of each part raised during the write, under the part — none
    /// where there is one part —, then the writer's own.
    /// </summary>
    private static PdfOperationReport Report(PdfSaveResult result, List<(PdfDocument Document, int From, int Part)> read, bool several)
    {
        var diagnostics = new List<PdfOperationDiagnostic>();

        foreach (var (document, from, part) in read)
        {
            var raised = document.Diagnostics;

            for (var i = from; i < raised.Count; i++)
            {
                diagnostics.Add(new PdfOperationDiagnostic(raised[i], several ? part : null));
            }
        }

        foreach (var diagnostic in result.Diagnostics)
        {
            diagnostics.Add(new PdfOperationDiagnostic(diagnostic));
        }

        return new PdfOperationReport(result.Report.Entries, diagnostics);
    }

    /// <summary>Gives where a part's outline goes: one with no title to nest under keeps its outline at the top level.</summary>
    internal static PdfOutlinePlacement Placement(PdfAssemblyPartOptions options) =>
        options.Outline == PdfOutlinePlacement.Nest && string.IsNullOrEmpty(options.Title) ? PdfOutlinePlacement.Keep : options.Outline;

    /// <summary>Gives the policies of the catalog's merges under <see cref="Options"/> and the options of each part of <paramref name="plan"/>.</summary>
    internal AssemblySettings Settings(IPdfAssemblyPlan plan)
    {
        var prefixes = new string[plan.Parts.Count];
        var groups = new string?[plan.Parts.Count];

        for (var p = 0; p < prefixes.Length; p++)
        {
            var options = plan.Parts[p].Part.Options;
            prefixes[p] = options.LabelPrefix ?? string.Empty;
            groups[p] = options.FieldGroupName;
        }

        return new AssemblySettings
        {
            PageLabels = Options.PageLabels,
            PageLabelPrefixes = prefixes,
            Structure = Options.Structure,
            FieldCollision = Options.FieldCollisions,
            FieldGroupNames = groups,
            ViewerPreferences = Options.ViewerPreferences,
            PageMode = Options.PageMode,
            PageLayout = Options.PageLayout,
            SignedParts = Options.SignedParts,
            CertifiedParts = Options.SaveOptions.AllowInvalidatingSignatures ? PdfCertifiedPartPolicy.Insist : Options.CertifiedParts,
        };
    }

    /// <summary>Gives the pages <paramref name="ranges"/> name in a document of <paramref name="count"/> pages, in order.</summary>
    internal static int[] Select(IReadOnlyList<PdfPageRange>? ranges, int count, int part, string parameter)
    {
        if (ranges is null)
        {
            if (count == 0)
            {
                throw new ArgumentException(Text($"Part {part} takes no page: its document has none."), parameter);
            }

            var all = new int[count];

            for (var i = 0; i < count; i++)
            {
                all[i] = i;
            }

            return all;
        }

        var length = 0L;

        foreach (var range in ranges)
        {
            if (range.Last >= count)
            {
                throw new ArgumentOutOfRangeException(
                    parameter,
                    Text($"Part {part} names page {(int)range.Last}, and its document has {count} {(count == 1 ? "page" : "pages")}, counted from 0."));
            }

            length += range.Count;
        }

        // Each range is within the document, and no page is taken twice: the pages taken are at most the document's.
        if (length > count)
        {
            throw Twice(parameter, part);
        }

        var pages = new int[(int)length];
        var seen = new bool[count];
        var at = 0;

        foreach (var range in ranges)
        {
            for (int page = range.First; page <= range.Last; page++)
            {
                if (seen[page])
                {
                    throw Twice(parameter, part, page);
                }

                seen[page] = true;
                pages[at++] = page;
            }
        }

        return pages;
    }

    /// <summary>
    /// Refuses <paramref name="pages"/> where they take one page object twice, which a tree that lists it twice gives two indexes:
    /// copied once each, the two would share their content.
    /// </summary>
    internal static void Distinct(PdfDocument document, int[] pages, int part, string parameter)
    {
        var list = document.Pages.Listed();
        var objects = new HashSet<PdfObjectId>();

        foreach (var page in pages)
        {
            if (list[page].Id is { Number: > 0 } id && !objects.Add(id))
            {
                throw new ArgumentException(
                    Text($"Part {part} takes page {page}, a page object its tree lists twice, taken already under another index: copied twice from one part, it would share its content with itself. Give the document as two parts instead."),
                    parameter);
            }
        }
    }

    /// <summary>Disposes every part of <paramref name="opened"/> from <paramref name="from"/>, each though one before throws.</summary>
    private static void Dispose(List<Opened> opened, int from)
    {
        for (var i = from; i < opened.Count; i++)
        {
            try
            {
                opened[i].Dispose();
            }
            catch when (i + 1 < opened.Count)
            {
                Dispose(opened, i + 1);
                throw;
            }
        }
    }

    /// <summary>Gives the document <paramref name="part"/> reads, opening it where the part names a file or a stream.</summary>
    private Opened Open(PdfAssemblyPart part, CancellationToken cancellationToken)
    {
        switch (part.Source)
        {
            case PdfAssemblyPartSource.File:
                return new Opened(new PdfReader(Options.ReaderOptions).Open(part.Path!, null, cancellationToken), null, true, 0);

            case PdfAssemblyPartSource.Stream:
                var stream = part.OpenStream!() ?? throw new InvalidOperationException("A part's stream factory gave no stream.");

                try
                {
                    return new Opened(new PdfReader(Options.ReaderOptions).Open(stream, null, cancellationToken), stream, true, 0);
                }
                catch
                {
                    stream.Dispose();
                    throw;
                }

            default:
                var document = PdfDocument.Of(part.Document!, "parts");
                return new Opened(document, null, false, document.Diagnostics.Count);
        }
    }

    private static ArgumentException Twice(string parameter, int part, int? page = null) => new(
        page is { } index
            ? Text($"Part {part} names page {index} twice: a page taken twice from one part would share its content with itself. Give the document as two parts instead.")
            : Text($"Part {part} names a page twice: a page taken twice from one part would share its content with itself. Give the document as two parts instead."),
        parameter);

    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// A part's document, with what the assembler opened for it, which it disposes — the document, then its stream —, and where
    /// its diagnostics stood when the assembler took it: at none for a document it opened, since opening is reading the part.
    /// </summary>
    private readonly record struct Opened(PdfDocument Document, Stream? Stream, bool Owned, int From) : IDisposable
    {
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
}
