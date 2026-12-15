using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Tests;

/// <summary>M06's assembly is deterministic (invariant 6): the same parts and options, written twice, give the same bytes.</summary>
public partial class CorpusAssemblyTests
{
    /// <summary>
    /// The merges of the acceptance table — forms, a contract and its exhibits, attached files, signed parts, page labels,
    /// tagged documents, conformance claims, annotations and the catalog's keys —, each set's files separated by a bar.
    /// </summary>
    public static TheoryData<string> MergedSets => new()
    {
        "documents/form/pyhanko-subscription-form-filled-dupont.pdf|documents/form/pyhanko-subscription-form-filled-martin.pdf|vendor/fr-licence-ouverte/libreoffice-cerfa-13983-form.pdf",
        "documents/contract/chromium-contract-fr.pdf|documents/contract/qpdf-exhibits-list-fr-uri-base.pdf|vendor/pikepdf/handwritten-cyclic-toc.pdf",
        "documents/invoice/qpdf-invoice-with-facturx-xml.pdf|vendor/zugferd/mustang-zugferd2-en16931-invoice.pdf|vendor/opf-format-corpus/pdfmaker10-word-file-attachment-annotation.pdf",
        "vendor/pyhanko/acrobat-reader-signed-twice.pdf|vendor/lu-legilux/antenna-house-legilux-memorial-pades-lta.pdf|vendor/us-federal/docusign-pdfkit-gsa-sf30-contract-modification.pdf|vendor/fr-licence-ouverte/libreoffice-cerfa-13983-form.pdf",
        "vendor/opf-format-corpus/word9-distiller405-usgs-nwql-volatile-organics-methods.pdf|vendor/docentric/fop-factur-x-visualization.pdf|vendor/pdf-association/handwritten-utf16le-strings.pdf|vendor/opf-format-corpus/distiller952-pscript5-kb-pdf-risk-inventory.pdf",
        "vendor/pdf-association/pdflib-pps-kraxi-pdfa2a-pdfua1-invoice.pdf|vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf|vendor/pdf-association/indesign15-pdfua1-form.pdf",
        "vendor/verapdf/pdfa1b-annotations-pass.pdf|vendor/verapdf/pdfa2b-content-pass.pdf",
        "vendor/opf-format-corpus/reader10-openoffice32-annotated-object-streams.pdf|vendor/fr-licence-ouverte/pdfmaker-acrobat-cerfa-12156-form.pdf|vendor/us-federal/omniform-usda-rd1924-5-hidden-widgets.pdf",
        "vendor/uk-ogl/indesign-acrobat-hmcts-n208-form.pdf|vendor/uk-ogl/pdfmaker21-ozev-sample-invoice.pdf|vendor/opf-format-corpus/pdfmaker707-word-law-library-iraq-legal-history.pdf",
    };

    [Theory]
    [MemberData(nameof(MergedSets))]
    public void Assembly_is_deterministic(string set)
    {
        var token = TestContext.Current.CancellationToken;
        var parts = new List<PdfAssemblyPart>();
        var files = set.Split('|');

        for (var i = 0; i < files.Length; i++)
        {
            parts.Add(PdfAssemblyPart.FromFile(Corpus.PathOf(files[i]), new PdfAssemblyPartOptions { Title = $"Part {i}" }));
        }

        var first = Merge(parts, token);
        var second = Merge(parts, token);

        first.Should().Equal(second, "the same parts and options write the same bytes, each write by an assembler of its own");
    }

    [Theory]
    [MemberData(nameof(MergedSets))]
    public async Task An_asynchronous_write_gives_the_synchronous_write_s_bytes_a_buffer_at_a_time(string set)
    {
        var token = TestContext.Current.CancellationToken;
        var parts = new List<PdfAssemblyPart>();
        var files = set.Split('|');

        for (var i = 0; i < files.Length; i++)
        {
            parts.Add(PdfAssemblyPart.FromFile(Corpus.PathOf(files[i]), new PdfAssemblyPartOptions { Title = $"Part {i}" }));
        }

        var assembler = Assembler();
        var plan = assembler.Analyze(parts, cancellationToken: token);
        var output = new AsyncOnlyWriteStream(yields: true);

        var report = await assembler.WriteAsync(plan, output, cancellationToken: token);

        output.Written.Should().Equal(Merge(parts, token), "the asynchronous write settles its streams where the synchronous one does");
        report.Entries.Should().Equal(assembler.Write(plan, Stream.Null, cancellationToken: token).Entries);
        output.LargestWrite.Should().BeLessThanOrEqualTo(3 * PdfOutputBuffer.Capacity, "the stream gets the buffer as it fills, not the document");
    }

    /// <summary>The assembler of these tests, under every policy that writes.</summary>
    private static PdfAssembler Assembler() => new(new PdfAssemblyOptions
    {
        SignedParts = PdfSignedPartPolicy.AttachOriginal,
        CertifiedParts = PdfCertifiedPartPolicy.Insist,
        FieldCollisions = PdfFieldCollisionPolicy.Nest,
        PageLabels = PdfPageLabelPlan.Continuous,
    });

    /// <summary>Analyzes and writes <paramref name="parts"/> with an assembler of its own, under every policy that writes.</summary>
    private static byte[] Merge(List<PdfAssemblyPart> parts, CancellationToken token)
    {
        var assembler = Assembler();
        var output = new MemoryStream();
        _ = assembler.Write(assembler.Analyze(parts, cancellationToken: token), output, cancellationToken: token);
        return output.ToArray();
    }
}
