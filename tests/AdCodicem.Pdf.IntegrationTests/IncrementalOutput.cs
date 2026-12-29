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
    public static string Write(RefereeOutput output, string file, out PdfSaveResult result) => Write(output, file, "update", out result);

    /// <summary>
    /// Saves <paramref name="file"/> with its <c>/Title</c> set as an incremental update, under a name that starts with
    /// <paramref name="prefix"/> — one of its own for a test whose collection runs beside another that writes the same
    /// update —, and gives the path written and what the save reported.
    /// </summary>
    public static string Write(RefereeOutput output, string file, string prefix, out PdfSaveResult result)
    {
        var written = output.PathOf($"{prefix}-{file.Replace('/', '_')}");
        using var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file));
        var info = document.Info?.Clone() ?? new PdfDictionary();
        info.Set(PdfName.Get("Title"), PdfString.FromText(Title));
        document.SetInfo(info);
        // Insisting: what these referees judge is what an update keeps of the file — its bytes, its signatures' ranges and
        // verdicts —, not what a certification's permissions allow, which the write guard refuses for a /Title edit (M04 slice 9).
        result = document.Save(written, new PdfSaveOptions { Mode = PdfSaveMode.Incremental, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });
        return written;
    }
}
