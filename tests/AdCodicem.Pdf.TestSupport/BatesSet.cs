using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.TestSupport;

/// <summary>
/// The set of documents M09 numbers as one: a case file of six pieces, then pages with damaged streams, a scan, a page shown turned, one with a
/// <c>/UserUnit</c>, and one whose content leaves states open.
/// </summary>
public static class BatesSet
{
    /// <summary>The documents, in the set's order.</summary>
    public static IReadOnlyList<string> Files { get; } =
    [
        "documents/contract/chromium-contract-fr.pdf",
        "vendor/uk-ogl/word2019-ccs-contract-schedule.pdf",
        "vendor/us-federal/xerox-workcentre-5335-ocr-hud-fonsi-linearized.pdf",
        "documents/invoice/libreoffice-invoice-fr.pdf",
        "vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf",
        "vendor/opf-format-corpus/pdfmaker7-powerpoint-va-cancer-database-course.pdf",
        "vendor/opf-format-corpus/distiller4-congress-hr1904-enrolled-bill.pdf",
        "vendor/opf-format-corpus/pdfmaker707-word-law-library-iraq-legal-history.pdf",
        "vendor/us-federal/acrobat3-import-irs-1040-1988-scan.pdf",
        "vendor/us-federal/distiller3-mac-msha-crusher-dust-card-1997.pdf",
        "vendor/pdf-association/handwritten-compacted-syntax.pdf",
        "vendor/node-signpdf/pdfkit-node-signpdf-unsigned-placeholder.pdf",
    ];

    /// <summary>Numbers the set from <c>ABC000001</c> on, the numbers mirrored in the page labels, and gives each document as saved to <paramref name="save"/>.</summary>
    /// <param name="save">Takes each file's name and its document.</param>
    /// <param name="configure">Adds to the numbering; nothing when null.</param>
    /// <returns>The map of the numbers.</returns>
    public static PdfBatesMap Write(Action<string, IPdfDocument> save, Action<PdfBatesNumberingBuilder>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(save);
        var numbering = PdfBatesNumbering.CreateBuilder().Prefixed("ABC").MirrorInPageLabels();
        configure?.Invoke(numbering);
        var stamper = new PdfStamper();
        var entries = new List<PdfBatesMapEntry>();
        var next = PdfBatesNumber.First;

        foreach (var file in Files)
        {
            using var document = new PdfReader().Open(Corpus.PathOf(file));
            var range = stamper.Number(document, numbering.Build(), next);
            save(file, document);
            entries.Add(new PdfBatesMapEntry(file, range));
            next = range.Next;
        }

        return new PdfBatesMap(entries);
    }
}
