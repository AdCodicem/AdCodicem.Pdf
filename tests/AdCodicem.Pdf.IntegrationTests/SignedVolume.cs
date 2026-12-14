using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// The volume M06's tenth slice is judged on: every page of the certified document, of three signed ones and of the Cerfa
/// form with its two empty signature fields, merged under <see cref="PdfSignedPartPolicy.AttachOriginal"/> with the
/// certification insisted on, so each signed part's original file travels with it.
/// </summary>
internal static class SignedVolume
{
    /// <summary>The parts, in the volume's order: the signed ones, then the Cerfa, which no original follows.</summary>
    public static readonly string[] Parts =
    [
        "vendor/us-federal/itext-govinfo-us-code-certified.pdf",
        "vendor/pyhanko/acrobat-reader-signed-twice.pdf",
        "vendor/lu-legilux/antenna-house-legilux-memorial-pades-lta.pdf",
        "vendor/us-federal/docusign-pdfkit-gsa-sf30-contract-modification.pdf",
        "vendor/fr-licence-ouverte/libreoffice-cerfa-13983-form.pdf",
    ];

    /// <summary>The parts whose original is attached: those holding a signature.</summary>
    public static IEnumerable<string> Signed => Parts.Take(4);

    /// <summary>Writes the volume into <paramref name="output"/>, under <paramref name="name"/>, and gives its path.</summary>
    public static string Write(RefereeOutput output, string name)
    {
        var path = output.PathOf(name);
        var documents = new List<PdfDocument>();

        try
        {
            var parts = new List<PageAssemblyWriter.Part>();

            foreach (var file in Parts)
            {
                var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file));
                documents.Add(document);
                parts.Add(new(document, [.. Enumerable.Range(0, document.Pages.Count)]));
            }

            var settings = AssemblySettings.Default with
            {
                SignedParts = PdfSignedPartPolicy.AttachOriginal,
                CertifiedParts = PdfCertifiedPartPolicy.Insist,
            };

            using var stream = File.Create(path);
            _ = PageAssemblyWriter.Write(parts, stream, null, default, settings);
        }
        finally
        {
            foreach (var document in documents)
            {
                document.Dispose();
            }
        }

        return path;
    }
}
