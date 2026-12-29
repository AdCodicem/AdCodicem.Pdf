namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>M09's Bates set held to pdf.js, as <see cref="BatesRefereeTests"/> holds it to qpdf: each page's label is the number stamped on it.</summary>
[Collection(PdfJsRefereeCollection.Name)]
public class BatesPdfJsRefereeTests(PdfJsRefereeContainer container, RefereeOutput output)
{
    [Fact]
    public async Task Pdf_js_labels_each_page_with_its_number()
    {
        Assert.SkipWhen(container.Unavailable is not null, container.Unavailable ?? string.Empty);
        var paths = new List<string>();
        var map = BatesSet.Write((file, document) =>
        {
            paths.Add(output.PathOf($"bates-pdfjs-{Path.GetFileName(file)}"));
            _ = document.Save(paths[^1]);
        });

        var labels = await new PdfJsReferee(container).PageLabelsAsync([.. paths]);

        for (var i = 0; i < paths.Count; i++)
        {
            var range = map.Entries[i].Range;
            labels[i].Should().Equal(Enumerable.Range(0, range.Count).Select(page => range.TextOf(Documents.PdfBatesNumber.Create(range.First.Value + page))), map.Entries[i].Name);
        }
    }

    /// <summary>With a suffix, a range a page: what the numbers say is all prefix.</summary>
    [Fact]
    public async Task Pdf_js_labels_each_page_with_its_number_and_its_suffix()
    {
        Assert.SkipWhen(container.Unavailable is not null, container.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        using var document = new Documents.PdfReader().Open(Corpus.PathOf(BatesSet.Files[0]), cancellationToken: token);
        var range = new Documents.PdfStamper().Number(document, Documents.PdfBatesNumbering.CreateBuilder().Prefixed("É-").Suffixed("-EN").MirrorInPageLabels().Build(), Documents.PdfBatesNumber.Create(99));
        var path = output.PathOf("bates-suffix-pdfjs.pdf");
        _ = document.Save(path, cancellationToken: token);

        var labels = await new PdfJsReferee(container).PageLabelsAsync([path]);

        labels[0].Should().Equal(Enumerable.Range(0, range.Count).Select(page => range.TextOf(Documents.PdfBatesNumber.Create(99 + page))));
    }
}
