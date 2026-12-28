using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M08's third slice on the corpus: the content pikepdf's parser refuses — inline images whose keys contradict each other, values
/// given by reference — is read whole, what is wrong with it reported; and operands split across two streams are joined.
/// </summary>
/// <remarks>What pikepdf reads, the integration suite holds the library to (<c>CorpusContentTests</c> there).</remarks>
public class CorpusContentTests
{
    [Theory]
    [InlineData("vendor/pdf-association/handwritten-inline-image-abbreviations.pdf", "syntax.key-repeated", 8)]
    [InlineData("vendor/pdf-association/handwritten-content-stream-indirect-refs.pdf", "content.inline-image-end-guessed syntax.unexpected-token", 1)]
    [InlineData("remote/ocrmypdf/pdfpen-imprints-split-content.pdf", "", 0)]
    public void Awkward_content_is_read_whole(string file, string codes, int inlineImages)
    {
        Assert.SkipUnless(File.Exists(Corpus.PathOf(file)), $"{file} is remote and was not fetched for this run");
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(Corpus.Get(file))).Open(Corpus.PathOf(file));
        var diagnostics = new PdfDiagnostics();
        var (operations, images, split) = (0, 0, false);

        foreach (var page in document.Pages)
        {
            var contents = page.Dictionary.Get(PdfName.Contents)!;
            var content = PdfContentSequence.Join(contents, document.Reader.Guard, document.Reader, diagnostics);
            using var reader = new PdfContentReader(content, diagnostics);
            var compatible = 0;

            while (reader.Read())
            {
                operations++;
                compatible += reader.Operator.SequenceEqual("BX"u8) ? 1 : reader.Operator.SequenceEqual("EX"u8) ? -1 : 0;
                (compatible > 0 || IsOperator(reader.Operator)).Should().BeTrue($"{Encoding.Latin1.GetString(reader.Operator)} is one of ISO 32000's");

                if (reader.Operator.SequenceEqual("BI"u8))
                {
                    images++;
                    reader.ToDictionary(reader.Image).ContainsKey(PdfName.Get("Width")).Should().BeTrue();
                }
            }

            if (contents is PdfArray pieces)
            {
                // Read one by one, the streams leave operands no operator follows, or an operator without its own.
                var apart = new PdfDiagnostics();

                foreach (var piece in pieces)
                {
                    _ = PdfContentBalance.Of(PdfContentSequence.Join(piece, document.Reader.Guard, document.Reader, apart), apart);
                }

                split |= apart.Any(diagnostic => diagnostic.Code == PdfDiagnosticCode.SyntaxTruncatedObject);
            }
        }

        operations.Should().BePositive();
        string.Join(' ', diagnostics.Select(diagnostic => diagnostic.Code.Value).Distinct().Order(StringComparer.Ordinal)).Should().Be(codes);
        images.Should().Be(inlineImages);
        split.Should().Be(file.Contains("split", StringComparison.Ordinal));
    }

    private static bool IsOperator(ReadOnlySpan<byte> name) =>
        " b B b* B* BDC BI BMC BT BX c cm CS cs d d0 d1 Do DP EMC ET EX f F f* G g gs h i j J K k l m M MP n q Q re RG rg ri s S SC sc SCN scn sh T* Tc Td TD Tf Tj TJ TL Tm Tr Ts Tw Tz v w W W* y ' \" "u8
            .IndexOf([(byte)' ', .. name, (byte)' ']) >= 0;
}
