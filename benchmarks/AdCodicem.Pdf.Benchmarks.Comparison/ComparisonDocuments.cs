namespace AdCodicem.Pdf.Benchmarks.Comparison;

/// <summary>
/// The corpus documents every library is measured on: real files from real producers, chosen to span a
/// one-page invoice to a thousand-page report, and read from memory so that no library pays for the disk.
/// </summary>
internal static class ComparisonDocuments
{
    /// <summary>A short name for each sound document, as the results tables show it, and its path under <c>tests/corpus</c>.</summary>
    private static readonly Dictionary<string, string> Paths = new(StringComparer.Ordinal)
    {
        ["invoice-1p"] = "documents/invoice/chromium-invoice-fr.pdf",                       // Chromium, object streams
        ["report-3p"] = "documents/report/libreoffice-report-fr.pdf",                       // LibreOffice, classic table
        ["form-10p"] = "vendor/fr-licence-ouverte/pdfmaker-acrobat-cerfa-12156-form.pdf",   // Acrobat, form, linearized
        ["tagged-21p"] = "vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf", // InDesign, PDF/UA, 3 updates
        ["journal-1000p"] = "documents/stress/reportlab-journal-1000-pages.pdf",            // ReportLab, 1000 pages
    };

    /// <summary>
    /// The damaged documents the repair benchmark reads: each needs its index rebuilt, from a one-page invoice whose index is
    /// gone to a 33-page Word export, so that every library has to recover the objects before it can write them.
    /// </summary>
    private static readonly Dictionary<string, string> DamagedPaths = new(StringComparer.Ordinal)
    {
        ["invoice-no-xref-1p"] = "documents/damaged/invoice-no-xref.pdf",
        ["report-shifted-3p"] = "documents/damaged/libreoffice-report-fr-shifted-offsets.pdf",
        ["cfr-damaged-19p"] = "vendor/opf-format-corpus/distiller3-dea-cfr-damaged.pdf",
        ["word-damaged-33p"] = "vendor/opf-format-corpus/pdfmaker707-word-law-library-iraq-legal-history.pdf",
    };

    /// <summary>
    /// The case files the merge benchmark assembles: the four short documents of four producers, then the same with the
    /// thousand-page journal after them, so that one set measures what each part costs and the other what each page does.
    /// </summary>
    private static readonly Dictionary<string, string[]> MergeSets = new(StringComparer.Ordinal)
    {
        ["4-docs-35p"] = ["invoice-1p", "report-3p", "form-10p", "tagged-21p"],
        ["5-docs-1035p"] = ["invoice-1p", "report-3p", "form-10p", "tagged-21p", "journal-1000p"],
    };

    public static IEnumerable<string> Names => Paths.Keys;

    public static IEnumerable<string> DamagedNames => DamagedPaths.Keys;

    public static IEnumerable<string> MergeSetNames => MergeSets.Keys;

    public static byte[] Load(string name) => File.ReadAllBytes(Path.Combine(CorpusRoot(), Paths[name]));

    public static byte[] LoadDamaged(string name) => File.ReadAllBytes(Path.Combine(CorpusRoot(), DamagedPaths[name]));

    public static byte[][] LoadMergeSet(string name) => [.. MergeSets[name].Select(Load)];

    private static string CorpusRoot()
    {
        // BenchmarkDotNet runs each benchmark from a generated project under bin/, so the repository is found
        // by walking up to the solution file rather than from a fixed relative path.
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "AdCodicem.Pdf.slnx")))
            {
                return Path.Combine(directory.FullName, "tests", "corpus");
            }
        }

        throw new DirectoryNotFoundException("The repository root (AdCodicem.Pdf.slnx) was not found above " + AppContext.BaseDirectory);
    }
}
