using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.TestSupport;

/// <summary>
/// The round trips M06's acceptance takes corpus documents through with the assembly service (<see cref="PdfAssembler"/>):
/// the unit suite's <c>CorpusAssemblyTests</c> holds the documents written to the library's reading of the sources, the
/// integration suite's referees to qpdf's and poppler's.
/// </summary>
public static class AssemblyRoundTrips
{
    /// <summary>
    /// Documents whose pages inherit what they show: a media box on the page tree's root only, media boxes on intermediate
    /// nodes of a damaged tree two levels deep, and a root <c>/Resources</c> every page of LibreOffice's invoice and reports
    /// overrides.
    /// </summary>
    public static IReadOnlyList<string> Inheriting { get; } =
    [
        "vendor/opf-format-corpus/pdfmaker9-word-distiller-pdfa1b-test-document.pdf",
        "vendor/opf-format-corpus/distiller3-dea-cfr-damaged.pdf",
        "documents/invoice/libreoffice-invoice-fr.pdf",
        "documents/report/libreoffice-report-fr.pdf",
        "documents/archival/libreoffice-report-pdfa2b.pdf",
    ];

    /// <summary>
    /// Writes the document at <paramref name="path"/>, whose pages inherit what they show, as M06's acceptance takes it: each
    /// page extracted alone through the assembler, then, saved as a full rewrite and as an incremental update in turn, its last
    /// page moved first — where it has two pages or more — and its first page turned a quarter clockwise.
    /// </summary>
    /// <param name="path">The document.</param>
    /// <param name="options">The options it is read with.</param>
    /// <param name="cancellationToken">Cancels the writes.</param>
    /// <returns>Each document written.</returns>
    public static List<InheritedPageEdit> EditInherited(string path, PdfReaderOptions options, CancellationToken cancellationToken)
    {
        var edits = new List<InheritedPageEdit>();
        var assembler = new PdfAssembler(new PdfAssemblyOptions { ReaderOptions = options });
        int count;

        using (var document = new PdfReader(options).Open(path, cancellationToken: cancellationToken))
        {
            count = document.Pages.Count;
        }

        for (var page = 0; page < count; page++)
        {
            var part = PdfAssemblyPart.FromFile(path, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)page)] });
            edits.Add(new($"page {page} extracted", Write(assembler, [part], cancellationToken), [page], Extracted: true, Turned: false));
        }

        foreach (var mode in (PdfSaveMode[])[PdfSaveMode.FullRewrite, PdfSaveMode.Incremental])
        {
            if (count > 1)
            {
                var moved = Save(path, options, pages => pages.Move((PdfPageIndex)(count - 1), (PdfPageIndex)0), mode, cancellationToken);
                int[] order = [count - 1, .. Enumerable.Range(0, count - 1)];
                edits.Add(new($"last page moved first, {mode}", moved, order, Extracted: false, Turned: false));
            }

            var turned = Save(path, options, pages => pages.Rotate((PdfPageIndex)0, PdfPageRotation.Clockwise90), mode, cancellationToken);
            edits.Add(new($"first page turned, {mode}", turned, [.. Enumerable.Range(0, count)], Extracted: false, Turned: true));
        }

        return edits;
    }

    /// <summary>
    /// Extracts each page of the document at <paramref name="path"/> alone, through the assembler, then joins the pages back,
    /// in order, through it; a certified document is copied all the same, since what is compared is its pages.
    /// </summary>
    /// <param name="path">The document.</param>
    /// <param name="options">The options it is read with, and the pages extracted from it.</param>
    /// <param name="cancellationToken">Cancels the round trip.</param>
    /// <returns>The bytes of the document joined back.</returns>
    public static byte[] ExtractAndRejoin(string path, PdfReaderOptions options, CancellationToken cancellationToken)
    {
        var assembler = new PdfAssembler(new PdfAssemblyOptions { ReaderOptions = options, CertifiedParts = PdfCertifiedPartPolicy.Insist });
        var pages = new List<byte[]>();

        using (var document = new PdfReader(options).Open(path, cancellationToken: cancellationToken))
        {
            for (var page = 0; page < document.Pages.Count; page++)
            {
                var part = PdfAssemblyPart.FromDocument(document, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)page)] });
                pages.Add(Write(assembler, [part], cancellationToken));
            }
        }

        return Write(assembler, pages.ConvertAll(page => PdfAssemblyPart.FromStream(() => new MemoryStream(page, 0, page.Length, false, true))), cancellationToken);
    }

    private static byte[] Save(string path, PdfReaderOptions options, Action<PdfPageCollection> edit, PdfSaveMode mode, CancellationToken cancellationToken)
    {
        using var document = new PdfReader(options).Open(path, cancellationToken: cancellationToken);
        edit(document.Pages);
        var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = mode }, cancellationToken: cancellationToken);
        return output.ToArray();
    }

    private static byte[] Write(PdfAssembler assembler, List<PdfAssemblyPart> parts, CancellationToken cancellationToken)
    {
        var output = new MemoryStream();
        _ = assembler.Write(assembler.Analyze(parts, cancellationToken: cancellationToken), output, cancellationToken: cancellationToken);
        return output.ToArray();
    }
}
