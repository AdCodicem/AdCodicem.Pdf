using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Writes a corpus document's incremental update for a referee to read: its <c>/Title</c> set, nothing else changed.</summary>
internal static class IncrementalOutput
{
    /// <summary>The title the update sets.</summary>
    public const string Title = "Updated incrementally";

    /// <summary>Saves <paramref name="file"/> with its <c>/Title</c> set as an incremental update, and gives the path written.</summary>
    public static string Write(RefereeOutput output, string file) => Write(output, file, out _);

    /// <summary>
    /// Saves <paramref name="file"/> with its <c>/Title</c> set as an incremental update, and gives the path written and what
    /// the save reported.
    /// </summary>
    public static string Write(RefereeOutput output, string file, out PdfSaveResult result)
    {
        var written = output.PathOf($"update-{file.Replace('/', '_')}");
        using var document = PdfDocument.Open(Corpus.PathOf(file), CorpusOptions.For(Corpus.Get(file)));
        var info = document.Info?.Clone() ?? new PdfDictionary();
        info.Set(PdfName.Get("Title"), PdfString.FromText(Title));
        document.SetInfo(info);
        result = document.Save(written, new PdfSaveOptions { Mode = PdfSaveMode.Incremental });
        return written;
    }
}
