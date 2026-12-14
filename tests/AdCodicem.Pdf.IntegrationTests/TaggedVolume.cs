using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// The volume M06's ninth slice is accepted on: three PDF/UA-1 documents, in <c>en</c>, <c>de-DE</c> and <c>en-GB</c>, merged
/// whole, in order, their structure nested under one <c>Part</c> element each.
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

    /// <summary>Writes the volume to <paramref name="path"/>.</summary>
    public static void Write(string path)
    {
        var documents = Files.Select(file => new PdfReader().Open(Corpus.PathOf(file))).ToList();

        try
        {
            using var stream = File.Create(path);
            _ = PageAssemblyWriter.Write(
                [.. documents.Select(document => new PageAssemblyWriter.Part(document, [.. Enumerable.Range(0, document.Pages.Count)]))], stream, null, default);
        }
        finally
        {
            foreach (var document in documents)
            {
                document.Dispose();
            }
        }
    }
}
