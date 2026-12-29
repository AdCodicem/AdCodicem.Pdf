using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Writes corpus documents with a page of another one under or over each of their pages (M09, slice 6), for the referees to read beside the two.</summary>
internal static class OverlaidOutput
{
    /// <summary>The document, the one whose page is drawn, the page, and whether it is drawn under the document's own.</summary>
    public static TheoryData<string, string, int, bool> Cases => new()
    {
        { "documents/invoice/libreoffice-invoice-fr.pdf", "documents/report/chromium-letterhead-fr.pdf", 0, true },
        { "documents/invoice/chromium-invoice-fr.pdf", "documents/report/chromium-letterhead-fr.pdf", 0, true },
        { "documents/invoice/reportlab-invoice.pdf", "documents/report/chromium-report-fr.pdf", 1, false },
    };

    /// <summary>Draws page <paramref name="index"/> of <paramref name="from"/> on every page of <paramref name="file"/>.</summary>
    /// <returns>The path written.</returns>
    public static string Write(RefereeOutput output, string file, string from, int index, bool under, string prefix, PdfSaveMode mode)
    {
        using var document = new PdfReader().Open(Corpus.PathOf(file));
        using var source = new PdfReader().Open(Corpus.PathOf(from));
        var stamp = PdfStamp.CreateBuilder().Page(source, (PdfPageIndex)index, PdfStampSize.FitPage);
        new PdfStamper().Stamp(document, (under ? stamp.Under() : stamp).Build());
        var path = output.PathOf($"{prefix}-{file.Replace('/', '_')}");
        _ = document.Save(path, new PdfSaveOptions { Mode = mode });
        return path;
    }
}
