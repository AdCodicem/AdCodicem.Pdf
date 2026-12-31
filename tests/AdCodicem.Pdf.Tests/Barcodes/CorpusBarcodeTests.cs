using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests.Barcodes;

/// <summary>Codes put on the documents of the corpus, as far as no decoder is needed: the integration tests of the same name read them.</summary>
public sealed class CorpusBarcodeTests
{
    private const string Journal = "documents/stress/reportlab-journal-1000-pages.pdf";
    private static readonly PdfStamper Stamper = new();
    private static readonly PdfBatesNumbering Numbering =
        PdfBatesNumbering.CreateBuilder().Prefixed("ABC").Barcode(page => Code128.Create(page.Bates), 144, 28, style => style.HideText()).Build();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void Stamping_a_certified_document_is_refused_unless_insisted()
    {
        var input = Corpus.Read("vendor/us-federal/itext-govinfo-us-code-certified.pdf");
        using var document = new PdfReader().Open(input);
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Barcode(Pdf417.Create("Received"), 90).AtTopRight().Build());
        var update = new PdfSaveOptions { Mode = PdfSaveMode.Incremental };
        using var output = new MemoryStream();

        FluentActions.Invoking(() => document.Save(output, update, cancellationToken: Token)).Should().Throw<PdfSignatureInvalidationException>()
            .Which.Permission.Should().Be(PdfSignaturePermissionKind.DocMdp);
        output.Length.Should().Be(0);

        var result = document.Save(output, update with { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: Token);
        output.ToArray().AsSpan(0, input.Length).SequenceEqual(input).Should().BeTrue("the revision certified is a byte-identical prefix of the update");
        result.Diagnostics.Contains(PdfDiagnosticCode.WriteSignatureInvalidated).Should().BeTrue();
    }

    [Fact]
    public void A_sepa_code_stamped_on_an_invoice_leaves_the_rest_as_it_was()
    {
        foreach (var file in InvoicesToPay.Files)
        {
            var input = Corpus.Read(file);
            using var original = new PdfReader().Open(input);
            var attached = Attached(original);
            attached.Should().HaveCount(Corpus.Get(file).Expect.Attachments?.Length ?? 0, file);

            InvoicesToPay.Stamp(file, document =>
            {
                using var updated = new MemoryStream();
                _ = document.Save(updated, new PdfSaveOptions { Mode = PdfSaveMode.Incremental }, cancellationToken: Token);
                updated.ToArray().AsSpan(0, input.Length).SequenceEqual(input).Should().BeTrue($"{file} is a byte-identical prefix of its update");

                using var rewritten = new MemoryStream();
                _ = document.Save(rewritten, new PdfSaveOptions { Mode = PdfSaveMode.FullRewrite }, cancellationToken: Token);

                foreach (var written in new[] { updated, rewritten })
                {
                    using var stamped = new PdfReader().Open(written.ToArray());
                    Attached(stamped).Should().BeEquivalentTo(attached, file);
                }
            });
        }

        static Dictionary<string, string> Attached(IPdfDocument document) => document.Attachments.ToDictionary(attachment => attachment.FileName, attachment =>
        {
            using var content = attachment.OpenRead();
            using var copy = new MemoryStream();
            content.CopyTo(copy);
            return Convert.ToHexString(copy.ToArray());
        });
    }

    /// <summary>What the save holds in memory is <see cref="StampMemoryTests"/>'s: here, what it writes.</summary>
    [Fact]
    public void Stamping_a_thousand_pages_holds_its_budget()
    {
        var empty = Written();
        var one = Written(PdfStamp.CreateBuilder().Drawing(100, 40, static _ => { }).AtBottomRight().Build());
        var shared = Written(PdfStamp.CreateBuilder().Barcode(Code128.Create("CASE-24-118"), 100, 40, style => style.HideText()).AtBottomRight().Build());
        var apart = Written(PdfStamp.CreateBuilder().Barcode(page => Code128.Create($"CASE-24-{page.Number:0000}"), 100, 40, style => style.HideText()).AtBottomRight().Build());

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"Bytes a page: {(one - empty) / 1000.0:0.0} for a stamp of nothing, {(shared - empty) / 1000.0:0.0} for a code all share, {(apart - empty) / 1000.0:0.0} for one each.");

        // Written once, the code is under a kilobyte in all; one of each page's own is a few hundred bytes in the page's stream.
        (shared - one).Should().BeInRange(1, 1000);
        ((apart - one) / 1000).Should().BeInRange(1, 400);
    }

    public static TheoryData<string> Numbered => [.. BatesSet.Files];

    [Theory]
    [MemberData(nameof(Numbered))]
    public void Removing_the_numbers_removes_their_codes(string file)
    {
        using var document = new PdfReader().Open(Corpus.PathOf(file), cancellationToken: Token);
        _ = Stamper.Number(document, Numbering, PdfBatesNumber.First);
        using var numbered = OverlaidDocument.Save(document, PdfSaveMode.Incremental).Written;

        for (var page = 0; page < numbered.Pages.Count; page++)
        {
            // Under the content, in the prefix, where what the page draws leaves no other place.
            var marked = StampedPage.Of(numbered, page);
            var operators = StampedPage.OperatorsOf(marked.Prefix.Contains("/Artifact", StringComparison.Ordinal) ? marked.Prefix : marked.Suffix);
            operators.Split(' ').Count(name => name == "re").Should().BeGreaterThan(20, $"page {page + 1} has the bars of its code");
        }

        Stamper.Remove(numbered, PdfMarkId.Bates).Should().Be(numbered.Pages.Count);
        using var removed = OverlaidDocument.Save(numbered, PdfSaveMode.FullRewrite).Written;
        using var original = (PdfDocument)new PdfReader().Open(Corpus.PathOf(file), cancellationToken: Token);

        for (var page = 0; page < original.Pages.Count; page++)
        {
            var content = Contents(original.Pages[(PdfPageIndex)page]);
            Contents(removed.Pages[(PdfPageIndex)page]).Should().Equal(content, $"page {page + 1} is as it was");
        }

        Contents(original.Pages[(PdfPageIndex)0]).Should().NotBeEmpty();

        static string[] Contents(PdfPage page) => page.Dictionary.Get(PdfName.Contents) switch
        {
            PdfArray streams => [.. streams.Select(stream => Decoded(stream.Resolve()))],
            { } stream => [Decoded(stream)],
            null => [],
        };

        static string Decoded(PdfObject stream) => Encoding.Latin1.GetString(((PdfStream)stream).Decode().Span);
    }

    /// <summary>Eight kinds of code, on the set of numbered documents, the invoices to pay, the PDF/UA form, the certified document and the journal.</summary>
    [Fact]
    public void Barcodes_are_deterministic()
    {
        string[] Files =
        [
            .. BatesSet.Files, .. InvoicesToPay.Files, "vendor/pdf-association/indesign15-pdfua1-form.pdf", "vendor/us-federal/itext-govinfo-us-code-certified.pdf", Journal,
        ];
        var before = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            var expected = Files.Select(Coded).ToArray();
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            var again = Files.Select(Coded).ToArray();

            for (var file = 0; file < expected.Length; file++)
            {
                again[file].AsSpan().SequenceEqual(expected[file]).Should().BeTrue(Files[file]);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }

        static byte[] Coded(string file)
        {
            using var document = new PdfReader().Open(Corpus.PathOf(file), cancellationToken: Token);
            MatrixBarcode[] codes =
            [
                Pdf417.Create(file), QrCode.Create(file), DataMatrix.Create(file), InvoicesToPay.Transfer.ToQrCode(),
                QrCode.Create(Gs1Data.Parse("(01)09506000134352(10)ABC123")), DataMatrix.Create(Gs1Data.Parse("(01)09506000134352(10)ABC123")),
            ];

            foreach (var (place, code) in codes.Index())
            {
                Stamper.Stamp(document, PdfStamp.CreateBuilder().KnownAs($"code-{place}").Barcode(code, 90.5).AtTopRight().Build());
            }

            Stamper.Stamp(document, PdfStamp.CreateBuilder().KnownAs("ean").Barcode(Ean13.Create("4006381333931"), 106.5, 73.5).AtTopLeft().Build());
            _ = Stamper.Number(document, Numbering, PdfBatesNumber.First);
            using var output = new MemoryStream();
            _ = document.Save(output, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: Token);
            return output.ToArray();
        }
    }

    private static long Written(params PdfStamp[] stamps)
    {
        using var document = new PdfReader().Open(Corpus.PathOf(Journal), cancellationToken: Token);

        foreach (var stamp in stamps)
        {
            Stamper.Stamp(document, stamp);
        }

        return document.Save(Stream.Null, new PdfSaveOptions { Mode = PdfSaveMode.FullRewrite }, cancellationToken: Token).BytesWritten;
    }
}
