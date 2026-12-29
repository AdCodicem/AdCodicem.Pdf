using System.Text.Json;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M06's second slice held to qpdf, through pikepdf: each committed document of several pages whose tree an edit can
/// change in place is turned, reordered, cut and given a blank page, saved as a full rewrite or an incremental update in
/// turn, and the pages qpdf lists in the file written agree page by page with those the reader lists
/// (<see cref="RefereePages"/>).
/// </summary>
[Collection(PythonRefereeCollection.Name)]
public class PageEditRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    public static TheoryData<string, PdfSaveMode> MultiPage()
    {
        // Each document is saved one way, the two ways alternating down the list: the step's time bound is the project's
        // CPU budget, and what a save mode does to the tree is the same whatever the document.
        var data = new TheoryData<string, PdfSaveMode>();
        var index = 0;

        foreach (var path in Corpus.PathsWhere(document =>
                     document.Origin != "remote" && !document.Expect.Encrypted && document.Expect.Pages is >= 3))
        {
            data.Add(path, index++ % 2 == 0 ? PdfSaveMode.FullRewrite : PdfSaveMode.Incremental);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(MultiPage))]
    public async Task Qpdf_lists_the_pages_an_edit_left(string file, PdfSaveMode mode)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        var options = CorpusOptions.For(Corpus.Get(file));
        var written = output.PathOf($"page-edit-{mode}-{Path.GetFileNameWithoutExtension(file)}.pdf");
        int expected;

        using (var document = new PdfReader(options).Open(Corpus.PathOf(file), cancellationToken: token))
        {
            var pages = document.Pages;
            expected = pages.Count;

            try
            {
                pages.Rotate((PdfPageIndex)0, PdfPageRotation.Clockwise90);
                pages.Move((PdfPageIndex)(pages.Count - 1), (PdfPageIndex)0);
                pages.RemoveAt((PdfPageIndex)1);
                pages.InsertBlank((PdfPageIndex)1, PdfRectangle.Letter);
            }
            catch (InvalidOperationException exception)
            {
                Assert.Skip($"{file}: {exception.Message}");
            }

            _ = document.Save(written, new PdfSaveOptions { Mode = mode, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: token);
        }

        var (exitCode, stdout, stderr) = await referee.RunScriptAsync("pikepdf_referee.py", ["pages", referee.Map(written)]);
        exitCode.Should().Be(0, stderr);
        using var answer = JsonDocument.Parse(stdout);
        using var saved = new PdfReader(options).Open(written, cancellationToken: token);

        saved.Pages.Count.Should().Be(expected, "one page went, a blank one came");
        RefereePages.Compare(saved.Pages, answer.RootElement.GetProperty("pages")).Should().BeEmpty($"qpdf lists the pages of {file} edited as the reader does");
    }
}
