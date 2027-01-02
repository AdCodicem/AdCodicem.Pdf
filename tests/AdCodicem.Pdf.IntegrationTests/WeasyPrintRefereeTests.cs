namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Holds what the pages of a document show of it in their margins to what WeasyPrint shows there.</summary>
[Collection(WeasyPrintRefereeCollection.Name)]
public class WeasyPrintRefereeTests(WeasyPrintRefereeContainer referee, RefereeOutput output)
{
    /// <summary>
    /// The paged report of the corpus is what its source makes: each page has, in its margins, what the referee puts there. So what the engine is held to, the
    /// file or the referee, is one thing.
    /// </summary>
    [Fact]
    public async Task The_paged_report_of_the_corpus_has_the_margins_its_source_makes()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var weasyprint = new WeasyPrintReferee(referee, output);
        var source = await File.ReadAllTextAsync(Path.Combine(Corpus.Root, "sources", "paged-report-fr.html"), TestContext.Current.CancellationToken);
        var document = Corpus.Documents.Single(one => one.File == "documents/report/weasyprint-paged-report-fr.pdf");

        var margins = (await weasyprint.MarginsAsync(source)).Single();
        var pages = await weasyprint.PagesOfAsync(document);

        pages.Should().HaveSameCount(margins);
        pages.Zip(margins)
            .SelectMany((pair, index) => pair.Second.Where(box => !Joined(pair.First).Contains(Joined(box.Value), StringComparison.Ordinal)).Select(box => $"page {index + 1}: {box}"))
            .Should().BeEmpty();
        margins.Select(page => page.GetValueOrDefault("bottom-right")).Should().Equal(Enumerable.Range(1, 15).Select(number => $"page {number} sur 15"));
    }

    private static string Joined(string text) => string.Concat(text.Where(character => !char.IsWhiteSpace(character)));
}
