using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;
using NSubstitute;

namespace AdCodicem.Pdf.Tests;

/// <summary>The time a page selection takes over a document of many pages, whose count a file chooses.</summary>
[Collection(TimingCollection.Name)]
public sealed class PageSelectionTimingTests
{
    [Fact]
    public void Naming_every_page_costs_the_pages_not_their_square()
    {
        // Some 0.4 million steps; the square, were the pages named so far gone over again at each page, 20 billion.
        var document = Substitute.For<IPdfDocument>();
        document.Pages.Count.Returns(200_000);
        var selection = PdfPageSelection.Parse("1-z");
        _ = selection.Resolve(document);

        var started = ThreadCpuTime.Used;
        var pages = selection.Resolve(document);
        var used = ThreadCpuTime.Used - started;

        pages.Should().HaveCount(200_000);
        used.Should().BeLessThan(TimeSpan.FromSeconds(1));
    }
}
