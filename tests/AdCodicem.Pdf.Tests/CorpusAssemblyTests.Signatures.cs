using System.Security.Cryptography;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's acceptance over signed, certified and portfolio parts (its tenth slice): a certified part is refused unless the
/// caller insists, a signed one is carried unsigned, a portfolio contributes its cover. Remote documents join on the nightly
/// job. What pyHanko and poppler say of the documents written is the integration suite's <c>SignedPartRefereeTests</c> and
/// <c>AttachedOriginalRefereeTests</c>.
/// </summary>
public partial class CorpusAssemblyTests
{
    private static readonly PdfName AssociatedFiles = PdfName.Get("AF");

    /// <summary>Every certified document the reader opens, encrypted ones excepted until M16.</summary>
    public static TheoryData<string> Certified => [.. Corpus.PathsWhere(document => !document.Expect.Encrypted &&
        document.Expect.Signatures is { } signatures && signatures.Any(signature => signature.Kind == "certification"))];

    [Theory]
    [MemberData(nameof(Certified))]
    public void Certified_documents_are_refused_unless_the_caller_insists(string file)
    {
        var entry = Corpus.Get(file);
        var path = Corpus.PathOf(file);
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(path);

        var refused = new MemoryStream();
        FluentActions.Invoking(() => document.Pages.Extract(refused, [(PdfPageIndex)0]))
            .Should().Throw<PdfSignatureInvalidationException>().Which.Permission.Should().Be(PdfSignaturePermissionKind.DocMdp);
        FluentActions.Invoking(() => PageAssemblyWriter.Write([new(document, [0])], refused, null, default))
            .Should().Throw<PdfSignatureInvalidationException>();
        refused.Length.Should().Be(0, "a refusal writes nothing");

        var output = new MemoryStream();
        var result = PageAssemblyWriter.Write([new(document, [0])], output, null, default, AssemblySettings.Default with
        {
            SignedParts = PdfSignedPartPolicy.AttachOriginal,
            CertifiedParts = PdfCertifiedPartPolicy.Insist,
        });
        using var written = new PdfReader().Open(output.ToArray());

        result.Report.Count(PdfOperationCode.CertificationVoided).Should().Be(1);
        NotCarried(result.Report).Should().Contain(entry.Expect.Signatures!.Where(signature => signature.Field is not null).Select(signature => signature.Field!));
        SignatureValues(written).Should().Be(0, "no signature is carried");

        // The original attached to the part's first page is the file, byte for byte.
        var files = (PdfArray)written.Pages[(PdfPageIndex)0].Dictionary.Get(AssociatedFiles)!;
        var original = (PdfStream)((PdfDictionary)files.Resolved(files.Count - 1)).GetDictionary(PdfName.Get("EF"))!.Get(PdfName.Get("F"))!;
        using var source = File.OpenRead(path);
        SHA256.HashData(original.GetRawBytes().Span).Should().Equal(SHA256.HashData(source));
    }

    [Fact]
    public void Signed_parts_are_carried_unsigned_and_reported()
    {
        string[] files =
        [
            "vendor/pyhanko/acrobat-reader-signed-twice.pdf",
            "vendor/lu-legilux/antenna-house-legilux-memorial-pades-lta.pdf",
            "vendor/us-federal/docusign-pdfkit-gsa-sf30-contract-modification.pdf",
            "vendor/fr-licence-ouverte/libreoffice-cerfa-13983-form.pdf",
        ];
        var documents = files.Select(file => new PdfReader(CorpusReadingTests.OptionsFor(Corpus.Get(file))).Open(Corpus.PathOf(file))).ToList();

        try
        {
            var output = new MemoryStream();
            var result = PageAssemblyWriter.Write(
                [.. documents.Select(document => new PageAssemblyWriter.Part(document, [.. Enumerable.Range(0, document.Pages.Count)]))], output, null, default);
            using var written = new PdfReader().Open(output.ToArray());

            // Each signature the manifest lists is named, once, with its part; the Cerfa's two empty fields are not.
            var expected = new List<(int Part, string Field)>();

            for (var part = 0; part < files.Length; part++)
            {
                foreach (var signature in Corpus.Get(files[part]).Expect.Signatures ?? [])
                {
                    expected.Add((part, signature.Field!));
                }
            }

            result.Report.Entries.Where(entry => entry.Code == PdfOperationCode.SignatureNotCarried)
                .Select(entry => (entry.Part!.Value, Name(entry.Message))).Should().BeEquivalentTo(expected);
            result.Report.Entries.Where(entry => entry.Code == PdfOperationCode.SignatureMaterialDropped)
                .Select(entry => entry.Part).Should().Equal([1, 2], "the /DSS of the PAdES B-LTA and DocuSign documents is left out");
            result.Report.Contains(PdfOperationCode.CertificationVoided).Should().BeFalse();
            SignatureValues(written).Should().Be(0, "no signature is carried");
            written.Catalog!.ContainsKey(PdfName.Get("DSS")).Should().BeFalse();
        }
        finally
        {
            foreach (var document in documents)
            {
                document.Dispose();
            }
        }
    }

    /// <summary>The remote Acrobat 9 portfolio, once fetched.</summary>
    public static TheoryData<string> Portfolio => [.. Corpus.PathsWhere(document => document.File == "remote/opf-format-corpus/acrobat9-portfolio-signed-3d.pdf")];

    [Theory(SkipTestWithoutData = true)]
    [MemberData(nameof(Portfolio))]
    public void A_portfolio_part_contributes_its_cover(string file)
    {
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(Corpus.Get(file))).Open(Corpus.PathOf(file));

        var output = new MemoryStream();
        var result = PageAssemblyWriter.Write([new(document, [.. Enumerable.Range(0, document.Pages.Count)])], output, null, default);
        using var written = new PdfReader().Open(output.ToArray());

        written.Pages.Count.Should().Be(document.Pages.Count, "its cover is merged");
        written.Catalog!.ContainsKey(PdfName.Get("Collection")).Should().BeFalse();
        result.Report.Entries.Single(entry => entry.Code == PdfOperationCode.PortfolioCoverOnly).Message.Should().Contain("its 5 members are not unpacked");
    }

    /// <summary>The fields the report's <see cref="PdfOperationCode.SignatureNotCarried"/> entries name.</summary>
    private static List<string> NotCarried(PdfOperationReport report) =>
        [.. report.Entries.Where(entry => entry.Code == PdfOperationCode.SignatureNotCarried).Select(entry => Name(entry.Message))];

    /// <summary>The field's name an entry gives in parentheses, after the field.</summary>
    private static string Name(string message)
    {
        var start = message.IndexOf(" (", StringComparison.Ordinal) + 2;
        return message[start..message.IndexOf(") held", start, StringComparison.Ordinal)];
    }

    /// <summary>The signature dictionaries — those with a byte range — the document written holds.</summary>
    private static int SignatureValues(PdfDocument document)
    {
        var count = 0;

        for (var number = 1; number <= document.ObjectCount; number++)
        {
            if (document.GetObject(new PdfObjectId(number)) is PdfDictionary dictionary && dictionary.ContainsKey(PdfName.Get("ByteRange")))
            {
                count++;
            }
        }

        return count;
    }
}
