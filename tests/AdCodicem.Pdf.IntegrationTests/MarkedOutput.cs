using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Writes a corpus document's incremental update for a referee to read: a line on every page, nothing else changed.</summary>
internal static class MarkedOutput
{
    /// <summary>
    /// Saves <paramref name="file"/> with a line on every page as an incremental update, a certification that forbids it broken,
    /// under a name that starts with <paramref name="prefix"/>, and gives the path written and what the save reported.
    /// </summary>
    public static string Write(RefereeOutput output, string file, string prefix, out PdfSaveResult result)
    {
        var written = output.PathOf($"{prefix}-{file.Replace('/', '_')}");
        using var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file));
        new PdfStamper().Stamp(document, PdfStamp.CreateBuilder().Line("Exhibit 1").Build());
        result = document.Save(written, new PdfSaveOptions { Mode = PdfSaveMode.Incremental, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });
        return written;
    }
}
