using System.Globalization;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M07's pruning held to qpdf's own, through pikepdf's <c>remove_unreferenced_resources</c>: on pages extracted alone from
/// documents whose pages share their resources, it finds nothing left to take out; on the same pages extracted whole, it does.
/// </summary>
/// <remarks>
/// That nothing a page shows is lost is <see cref="PageCopyRefereeTests"/>'s: it extracts every page of the committed corpus
/// alone, pruned, and compares the text pdftotext reads.
/// </remarks>
[Collection(PythonRefereeCollection.Name)]
public class ResourceUsageRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    private readonly PikepdfReferee _pikepdf = new(referee);

    [Theory]
    [InlineData("vendor/lu-legilux/fop22-legilux-memorial-seal-renewed-timestamps.pdf")]
    [InlineData("vendor/us-federal/finereader8-frb-sr0115-examiner-guidance.pdf")]
    [InlineData("documents/invoice/libreoffice-invoice-fr.pdf")]
    [InlineData("documents/report/libreoffice-report-fr.pdf")]
    [InlineData("documents/archival/libreoffice-report-pdfa2b.pdf")]
    public async Task Qpdf_finds_no_unreferenced_resource_in_an_extracted_page(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        var (pruned, whole) = (new List<string>(), new List<string>());

        using (var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file), cancellationToken: token))
        {
            for (var page = 0; page < document.Pages.Count; page++)
            {
                pruned.Add(Extract(document, page, prune: true, file));
                whole.Add(Extract(document, page, prune: false, file));
            }
        }

        var judged = await _pikepdf.UnreferencedAsync([.. pruned, .. whole]);

        for (var page = 0; page < pruned.Count; page++)
        {
            judged[page].Warnings.Should().BeEmpty();
            judged[page].Removed.Should().BeEmpty($"{file}, page {page}: nothing is left for qpdf to take out");
            judged[page].Kept.Should().Be(judged[pruned.Count + page].Kept, $"{file}, page {page}: what qpdf leaves of the page extracted whole is what was kept");
        }

        judged.Skip(pruned.Count).Any(document => document.Removed.Count > 0).Should().BeTrue( "the pages extracted whole carry what their document shares");
    }

    private string Extract(PdfDocument document, int page, bool prune, string file)
    {
        var path = output.PathOf(string.Create(CultureInfo.InvariantCulture, $"usage-{(prune ? "pruned" : "whole")}-{page}-{Path.GetFileName(file)}"));
        using var stream = File.Create(path);
        _ = document.Pages.Extract(stream, [(PdfPageIndex)page], new PdfSaveOptions { PruneResources = prune, AllowInvalidatingSignatures = true });
        return path;
    }
}
