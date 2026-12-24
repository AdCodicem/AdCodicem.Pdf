using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>A document split where its labels change, held to pdf.js: each part keeps the labels its pages had.</summary>
[Collection(PdfJsRefereeCollection.Name)]
public class SplitPdfJsRefereeTests(PdfJsRefereeContainer container, RefereeOutput output)
{
    [Fact]
    public async Task Splitting_by_label_range_follows_the_labels()
    {
        Assert.SkipWhen(container.Unavailable is not null, container.Unavailable ?? string.Empty);
        const string file = "vendor/opf-format-corpus/word9-distiller405-usgs-nwql-volatile-organics-methods.pdf";
        var expected = Corpus.Get(file).Expect.PageLabels!;

        var parts = CorpusSplitTests.Split(output, file, PdfSplitStrategy.ByLabels(), "labels");
        var labels = await new PdfJsReferee(container).PageLabelsAsync([.. parts.Select(part => part.Path)]);

        parts.Should().HaveCount(3, "unlabeled pages, lower roman, then decimal");

        for (var i = 0; i < parts.Count; i++)
        {
            var own = parts[i].Part.Pages.Select(page => expected[(int)page]).ToList();

            // Of a part whose pages have no label, pdf.js says that it has none, or that each is empty.
            (labels[i] ?? [.. own.Select(_ => string.Empty)]).Should().Equal(own, parts[i].Part.Title);
        }
    }
}
