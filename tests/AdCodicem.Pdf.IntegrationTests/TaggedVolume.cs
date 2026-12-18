using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// The volume M06's ninth slice is accepted on: three PDF/UA-1 documents, in <c>en</c>, <c>de-DE</c> and <c>en-GB</c>, merged
/// in order — each whole, or page by page —, their structure nested under one <c>Part</c> element a part; and the insertion in
/// place (#1038) on the same three.
/// </summary>
public static class TaggedVolume
{
    /// <summary>The documents merged, in order, as the manifest names them.</summary>
    public static readonly string[] Files =
    [
        "vendor/pdf-association/pdflib-pps-kraxi-pdfa2a-pdfua1-invoice.pdf",
        "vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf",
        "vendor/pdf-association/indesign15-pdfua1-form.pdf",
    ];

    /// <summary>
    /// Writes the volume to <paramref name="path"/>: each document as one part, or, <paramref name="paged"/>, each of its pages
    /// as a part of its own, every part of a document sharing what its structure holds (#944).
    /// </summary>
    public static void Write(string path, bool paged = false)
    {
        var documents = Files.Select(file => new PdfReader().Open(Corpus.PathOf(file))).ToList();

        try
        {
            using var stream = File.Create(path);
            _ = PageAssemblyWriter.Write(
                [.. documents.SelectMany(document => paged
                    ? Enumerable.Range(0, document.Pages.Count).Select(page => new PageAssemblyWriter.Part(document, [page]))
                    : [new PageAssemblyWriter.Part(document, [.. Enumerable.Range(0, document.Pages.Count)])])],
                stream,
                null,
                default);
        }
        finally
        {
            foreach (var document in documents)
            {
                document.Dispose();
            }
        }
    }

    /// <summary>
    /// Writes to <paramref name="path"/> the German chapter edited in place, saved in <paramref name="mode"/>: the invoice
    /// inserted before its eleventh page, the form after its last, each document's structure nested under a <c>Part</c>
    /// element of its own.
    /// </summary>
    public static void InsertInPlace(string path, PdfSaveMode mode)
    {
        using var invoice = new PdfReader().Open(Corpus.PathOf(Files[0]));
        using var chapter = new PdfReader().Open(Corpus.PathOf(Files[1]));
        using var form = new PdfReader().Open(Corpus.PathOf(Files[2]));
        var pages = chapter.Pages.Count;

        chapter.Pages.Insert((PdfPageIndex)10, invoice);
        chapter.Pages.Insert((PdfPageIndex)(pages + 1), form);

        using var stream = File.Create(path);
        _ = chapter.Save(stream, new PdfSaveOptions { Mode = mode });
    }
}
