using System.Text.Json;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M06's first slice held to pikepdf: every committed document's pages, as <see cref="PdfDocument.Pages"/> lists them,
/// agree page by page with what pikepdf lists once qpdf has pushed each page's inherited attributes down onto it — its
/// object, its boxes, its rotation, its user unit and its resources (<see cref="RefereePages"/>).
/// </summary>
[Collection(PythonRefereeCollection.Name)]
public class PageTreeRefereeTests(PythonRefereeContainer referee)
{
    /// <summary>
    /// The documents whose pages qpdf lists otherwise, and why: each a reading the reader and the manifest settled before.
    /// </summary>
    private static readonly Dictionary<string, string> QpdfListsOtherwise = new(StringComparer.Ordinal)
    {
        ["vendor/pdf-association/handwritten-dict-is-stream.pdf"] =
            "its one page is a stream, whose dictionary the reader reads as the page, and the manifest counts; qpdf lists no page",
        ["documents/damaged/finereader8-frb-sr0115-examiner-guidance-truncated-tail.pdf"] = "pikepdf cannot open it: the page tree's root went with the tail",
        ["documents/damaged/pdfmaker707-word-va-esig-developer-guide-zeroed-block.pdf"] =
            "pikepdf cannot open it: the block zeroed held the page tree's root, which qpdf finds no other way",
        ["documents/damaged/qpdf-objstm-report-no-xref.pdf"] = "pikepdf cannot open it: its trailer went with its cross-reference stream",
        ["documents/damaged/reportlab-subscription-form-truncated-tail.pdf"] = "pikepdf cannot open it: the page tree's root went with the tail",
    };

    public static TheoryData<string> Committed()
    {
        var data = new TheoryData<string>();

        foreach (var path in Corpus.PathsWhere(document => document.Origin != "remote" && !document.Expect.Encrypted))
        {
            data.Add(path);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Committed))]
    public async Task Every_page_resolves_what_it_inherits_as_pikepdf_pushes_it_down(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var (exitCode, stdout, stderr) = await referee.RunScriptAsync("pikepdf_referee.py", ["pages", referee.Map(file)]);
        using var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);

        if (QpdfListsOtherwise.TryGetValue(file, out var reason))
        {
            // Held to the disagreement named, so that another is a change to look at.
            if (exitCode == 0)
            {
                using var otherwise = JsonDocument.Parse(stdout);
                otherwise.RootElement.GetProperty("pages").GetArrayLength().Should().NotBe(document.Pages.Count, reason);
            }

            return;
        }

        exitCode.Should().Be(0, stderr);
        using var answer = JsonDocument.Parse(stdout);

        RefereePages.Compare(document.Pages, answer.RootElement.GetProperty("pages")).Should().BeEmpty($"{file} lists its pages as pikepdf does");
    }
}
