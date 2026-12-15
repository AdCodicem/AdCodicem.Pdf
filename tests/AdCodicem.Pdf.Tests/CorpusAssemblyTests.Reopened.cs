using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's assembly service writes parts given as files one at a time — each opened again for the merges' analysis, then for its
/// copy, and closed after — and the document it writes is the one the same parts held open throughout write.
/// </summary>
public partial class CorpusAssemblyTests
{
    /// <summary>
    /// Parts that carry what the merges keep between their analysis and their copy: forms that collide, named destinations
    /// and outlines, embedded files, a signed part whose original is attached; each set's files separated by a bar.
    /// </summary>
    public static TheoryData<string> ReopenedSets => new()
    {
        "documents/form/pyhanko-subscription-form-filled-dupont.pdf|documents/form/pyhanko-subscription-form-filled-martin.pdf|vendor/fr-licence-ouverte/libreoffice-cerfa-13983-form.pdf",
        "documents/contract/chromium-contract-fr.pdf|vendor/pikepdf/handwritten-cyclic-toc.pdf|documents/contract/chromium-contract-fr.pdf",
        "documents/invoice/qpdf-invoice-with-facturx-xml.pdf|vendor/zugferd/mustang-zugferd2-en16931-invoice.pdf|vendor/opf-format-corpus/pdfmaker10-word-file-attachment-annotation.pdf",
        "vendor/pyhanko/acrobat-reader-signed-twice.pdf|documents/form/pyhanko-subscription-form-filled-dupont.pdf",
    };

    [Theory]
    [MemberData(nameof(ReopenedSets))]
    public void Parts_opened_again_for_each_pass_write_what_parts_held_open_write(string set)
    {
        var files = set.Split('|');
        var token = TestContext.Current.CancellationToken;
        var assembler = new PdfAssembler(new PdfAssemblyOptions
        {
            SignedParts = PdfSignedPartPolicy.AttachOriginal,
            FieldCollisions = PdfFieldCollisionPolicy.Nest,
            SaveOptions = new PdfSaveOptions { DocumentId = new PdfDocumentId(new byte[16], new byte[16]) },
        });
        var reopened = new List<PdfAssemblyPart>();
        var held = new List<PdfAssemblyPart>();
        var documents = new List<PdfDocument>();

        try
        {
            for (var i = 0; i < files.Length; i++)
            {
                var path = Corpus.PathOf(files[i]);
                var options = new PdfAssemblyPartOptions { Title = $"Part {i}" };
                reopened.Add(PdfAssemblyPart.FromFile(path, options));
                var document = new PdfReader().Open(path, cancellationToken: token);
                documents.Add(document);
                held.Add(PdfAssemblyPart.FromDocument(document, options));
            }

            var fromFiles = new MemoryStream();
            var reopenedReport = assembler.Write(assembler.Analyze(reopened, cancellationToken: token), fromFiles, cancellationToken: token);
            var fromDocuments = new MemoryStream();
            var heldReport = assembler.Write(assembler.Analyze(held, cancellationToken: token), fromDocuments, cancellationToken: token);

            fromFiles.ToArray().Should().Equal(fromDocuments.ToArray(), "a part opened again reads the same file");
            reopenedReport.Entries.Should().Equal(heldReport.Entries);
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
