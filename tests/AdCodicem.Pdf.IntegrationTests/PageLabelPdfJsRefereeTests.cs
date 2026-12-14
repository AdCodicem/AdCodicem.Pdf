using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M06's fifth slice held to pdf.js, as <see cref="PageLabelRefereeTests"/> holds it to qpdf: pdf.js labels the corpus as
/// the manifest records qpdf's labels, and labels the merged sets as each page-label plan asks, so the two agree on them.
/// </summary>
[Collection(PdfJsRefereeCollection.Name)]
public class PageLabelPdfJsRefereeTests(PdfJsRefereeContainer container, RefereeOutput output)
{
    [Fact]
    public async Task Pdf_js_labels_the_corpus_as_the_manifest_records()
    {
        Assert.SkipWhen(container.Unavailable is not null, container.Unavailable ?? string.Empty);
        var files = Corpus.PathsWhere(document => document.Expect.PageLabels is not null && !document.Expect.Encrypted)
            .Where(file => File.Exists(Corpus.PathOf(file)))
            .ToArray();

        var labels = await new PdfJsReferee(container).PageLabelsAsync(files);

        for (var i = 0; i < files.Length; i++)
        {
            labels[i].Should().Equal(Corpus.Get(files[i]).Expect.PageLabels, $"pdf.js labels {files[i]} as qpdf does");
        }
    }

    [Fact]
    public async Task Pdf_js_labels_the_merged_sets_as_each_plan_asks()
    {
        Assert.SkipWhen(container.Unavailable is not null, container.Unavailable ?? string.Empty);
        var sets = PageLabelRefereeTests.MergedSets().ToArray();
        var paths = new string[sets.Length];

        for (var i = 0; i < sets.Length; i++)
        {
            paths[i] = output.PathOf($"labels-pdfjs-merged-{sets[i].Name}.pdf");
            await File.WriteAllBytesAsync(paths[i], PageLabelRefereeTests.MergedSet(sets[i].Settings), TestContext.Current.CancellationToken);
        }

        var labels = await new PdfJsReferee(container).PageLabelsAsync(paths);

        for (var i = 0; i < sets.Length; i++)
        {
            labels[i].Should().Equal(sets[i].Labels, $"pdf.js labels the set merged under {sets[i].Name} as the plan asks");
        }
    }
}
