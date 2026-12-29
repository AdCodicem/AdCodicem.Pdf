using System.Globalization;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Writes corpus documents whose pages were given another geometry, for the referees to read beside the original.</summary>
internal static class GeometryOutput
{
    /// <summary>The documents M09 fits to A4: Letter with links, landscape, a card, two sizes, a user unit, an origin below 0, markup, fields, gradients.</summary>
    public static TheoryData<string> Fitted =>
    [
        "vendor/us-federal/finereader8-frb-sr0115-examiner-guidance.pdf",
        "vendor/opf-format-corpus/pdfmaker707-word-va-esig-developer-guide.pdf",
        "vendor/opf-format-corpus/ibooks-author11-quartz-lorem-ipsum.pdf",
        "vendor/us-federal/distiller3-mac-msha-crusher-dust-card-1997.pdf",
        "vendor/us-federal/acrobat3-import-irs-1040-1988-scan.pdf",
        "vendor/pdf-association/handwritten-compacted-syntax.pdf",
        "vendor/us-federal/xerox-workcentre-5755-ocr-hud-fonsi-mrc.pdf",
        "vendor/opf-format-corpus/reader10-openoffice32-annotated-object-streams.pdf",
        .. Turned.Select(row => row.Data),
        "documents/report/chromium-activity-report-cover-fr.pdf",
    ];

    /// <summary>The documents with turned pages, some of them remote.</summary>
    public static TheoryData<string> Turned =>
    [
        "vendor/opf-format-corpus/pdfmaker7-powerpoint-va-cancer-database-course.pdf",
        .. Corpus.PathsWhere(document => Path.GetFileName(document.File) is
            "distiller7-pscript5-census-housing-units-2005.pdf" or "distiller952-pscript5-kb-pdf-risk-inventory.pdf" or
            "docusign-pdfkit-gsa-sf30-contract-modification.pdf" or "epson-scan-indirect-rotate.pdf" or
            "dss-signed-widget-self-parent-startxref-past-eof.pdf" or "ricoh-docusign-itextsharp-state-contract-amendment.pdf"),
        "documents/report/qpdf-turned-annotated-pages-fr.pdf",
    ];

    /// <summary>Changes the pages of <paramref name="file"/> and saves it under a name that starts with <paramref name="prefix"/>.</summary>
    public static string Write(RefereeOutput output, string file, string prefix, Action<IPdfPageCollection> change, PdfSaveMode mode = PdfSaveMode.FullRewrite)
    {
        Assert.SkipUnless(File.Exists(Corpus.PathOf(file)), $"{file} is remote and was not fetched for this run");
        using var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file));
        change(document.Pages);
        var path = output.PathOf($"{prefix}-{file.Replace('/', '_')}");
        _ = document.Save(path, new PdfSaveOptions { Mode = mode, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });
        return path;
    }

    /// <summary>
    /// Gives where a page shown <paramref name="width"/> by <paramref name="height"/> puts its points once fitted and centered on one
    /// shown <paramref name="fittedWidth"/> by <paramref name="fittedHeight"/>: both sizes the referee's.
    /// </summary>
    public static Func<double, double, (double X, double Y)> Placement(double width, double height, double fittedWidth, double fittedHeight)
    {
        var scale = Math.Min(fittedWidth / width, fittedHeight / height);
        var (left, top) = ((fittedWidth - (scale * width)) / 2, (fittedHeight - (scale * height)) / 2);
        return (x, y) => (left + (scale * x), top + (scale * y));
    }

    /// <summary>Whether a referee's sizes are A4's, either way up, within its rounding.</summary>
    public static bool IsA4(double width, double height) =>
        Math.Abs(Math.Min(width, height) - 595.276) < 0.01 && Math.Abs(Math.Max(width, height) - 841.89) < 0.01;

    /// <summary>Gives a line in the invariant culture.</summary>
    public static string Line(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
