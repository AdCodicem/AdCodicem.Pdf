namespace AdCodicem.Pdf.TestSupport;

/// <summary>
/// The corpus documents M06's fourth slice merges into volumes (<c>docs/milestones/M06.md</c>, acceptance): each list is
/// merged whole, in its order, by the unit suite's <c>CorpusAssemblyTests</c> and by the integration suite's referees.
/// </summary>
public static class AssemblyVolumes
{
    /// <summary>A contract, its two appendices — the book chapter with 26 internal links, named destinations and a
    /// seven-item outline — and generated pages.</summary>
    public static IReadOnlyList<string> Contract { get; } =
    [
        "documents/contract/chromium-contract-fr.pdf",
        "vendor/uk-ogl/word2019-ccs-contract-schedule.pdf",
        "vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf",
        "documents/report/chromium-report-fr.pdf",
    ];

    /// <summary>The same report through three producers: the same eight named destinations in each.</summary>
    public static IReadOnlyList<string> Colliding { get; } =
    [
        "documents/report/chromium-report-fr.pdf",
        "documents/report/qpdf-objstm-report.pdf",
        "documents/archival/qpdf-linearized-report.pdf",
    ];

    /// <summary>Outlines, internal and URI links, destination name trees and pages turned a quarter, from five producers.</summary>
    public static IReadOnlyList<string> Outlined { get; } =
    [
        "vendor/opf-format-corpus/word9-distiller405-usgs-nwql-volatile-organics-methods.pdf",
        "vendor/opf-format-corpus/pdfmaker707-word-va-esig-developer-guide.pdf",
        "vendor/opf-format-corpus/pdfmaker7-powerpoint-va-cancer-database-course.pdf",
        "vendor/opf-format-corpus/pdfmaker707-word-law-library-iraq-legal-history.pdf",
        "vendor/eu-publications/3heights-eu-consolidated-regulation-2026.pdf",
    ];
}
