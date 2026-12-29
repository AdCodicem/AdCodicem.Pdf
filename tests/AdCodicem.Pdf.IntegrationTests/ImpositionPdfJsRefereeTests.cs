using System.Globalization;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M09's twelfth slice held to pdf.js: on the sheets of a document, every link and bookmark opens the sheet that holds the page it
/// opened, and follows the address it followed.
/// </summary>
[Collection(PdfJsRefereeCollection.Name)]
public class ImpositionPdfJsRefereeTests(PdfJsRefereeContainer referee, RefereeOutput output)
{
    [Fact]
    public async Task Pdfjs_opens_from_every_link_and_bookmark_the_sheet_of_the_page_it_opened()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        string[] files =
        [
            "documents/report/chromium-report-fr.pdf",
            "vendor/opf-format-corpus/distiller952-pscript5-kb-pdf-risk-inventory.pdf",
            "vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf",
            .. AssemblyVolumes.Outlined,
        ];
        var plans = new List<IPdfImpositionPlan>();
        var paths = new List<string>();

        foreach (var file in files)
        {
            var sheets = output.PathOf(string.Create(CultureInfo.InvariantCulture, $"imposed-pdfjs-{plans.Count}.pdf"));
            plans.Add(ImpositionRefereeTests.Impose(file, sheets, options => options.AsBooklet()));
            paths.Add(file);
            paths.Add(sheets);
        }

        var views = await new PdfJsReferee(referee).NavigationAsync([.. paths]);
        views.Sum(view => view.Links.Sum(page => page.Count)).Should().BePositive();

        for (var i = 0; i < files.Length; i++)
        {
            var (before, after, plan) = (views[2 * i], views[(2 * i) + 1], plans[i]);
            var sheetOf = new Dictionary<int, int>();

            for (var sheet = 0; sheet < plan.Sheets.Count; sheet++)
            {
                foreach (var cell in plan.Sheets[sheet].Cells.OfType<PdfImposedPage>())
                {
                    sheetOf[cell.Page.Value] = sheet;
                }
            }

            after.Links.Should().HaveCount(plan.Sheets.Count);
            after.Outline.Should().Equal(before.Outline.Select(item => item with { Page = Sheet(item.Page) }), $"{files[i]}'s bookmarks");

            for (var sheet = 0; sheet < plan.Sheets.Count; sheet++)
            {
                after.Links[sheet].Should().Equal(
                    plan.Sheets[sheet].Cells.OfType<PdfImposedPage>().SelectMany(cell => before.Links[cell.Page.Value])
                        .Where(link => link.Page is not null || link.Uri is not null).Select(link => link with { Page = Sheet(link.Page) }),
                    $"{files[i]}, sheet {sheet}");
            }

            int? Sheet(int? page) => page is { } at ? sheetOf[at] : null;
        }
    }
}
