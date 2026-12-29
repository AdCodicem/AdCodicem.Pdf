using System.Text.RegularExpressions;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M07's splitting on the corpus: a page extracted from documents whose pages share their resources carries none its content
/// does not name.
/// </summary>
/// <remarks>What pikepdf's <c>remove_unreferenced_resources</c> finds left to remove is the integration suite's <c>ResourceUsageRefereeTests</c>.</remarks>
public partial class CorpusSplitTests
{
    [Theory]
    [InlineData("vendor/lu-legilux/fop22-legilux-memorial-seal-renewed-timestamps.pdf")]
    [InlineData("vendor/us-federal/finereader8-frb-sr0115-examiner-guidance.pdf")]
    [InlineData("documents/invoice/libreoffice-invoice-fr.pdf")]
    [InlineData("documents/report/libreoffice-report-fr.pdf")]
    [InlineData("documents/archival/libreoffice-report-pdfa2b.pdf")]
    public void Extracted_pages_carry_no_unused_resource(string file)
    {
        var options = CorpusReadingTests.OptionsFor(Corpus.Get(file));
        using var document = new PdfReader(options).Open(Corpus.PathOf(file));
        var (whole, pruned, entries) = (0L, 0L, 0);

        for (var i = 0; i < document.Pages.Count; i++)
        {
            var (kept, left) = (new MemoryStream(), new MemoryStream());
            _ = document.Pages.Extract(kept, [(PdfPageIndex)i], new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures, PruneResources = false });
            var report = document.Pages.Extract(left, [(PdfPageIndex)i], new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }).Report;
            whole += kept.Length;
            pruned += left.Length;
            report.Contains(PdfOperationCode.ResourcesKept).Should().BeFalse($"page {i}'s content decodes whole");

            using var extracted = new PdfReader(options).Open(left.ToArray());
            var page = extracted.Pages[(PdfPageIndex)0];
            var content = Content(page.Dictionary.Get(PdfName.Contents));

            foreach (var category in new[] { PdfName.Font, PdfName.XObject })
            {
                foreach (var (name, _) in page.Resources?.GetDictionary(category) ?? new PdfDictionary())
                {
                    entries++;
                    content.Should().MatchRegex($@"/{Regex.Escape(name.Value)}(?![^\s()<>\[\]{{}}/%])", $"page {i} carries {category.Value}/{name.Value}");
                }
            }
        }

        entries.Should().BePositive("the pages write text");

        pruned.Should().BeLessThan(whole, "its pages share more than each uses");
    }

    private static string Content(PdfObject? value) => string.Join('\n', (value is PdfArray pieces ? pieces.Select(piece => piece.Resolve()) : [value ?? PdfNull.Instance])
        .OfType<PdfStream>()
        .Select(stream => System.Text.Encoding.Latin1.GetString(stream.Decode().Span)));
}
