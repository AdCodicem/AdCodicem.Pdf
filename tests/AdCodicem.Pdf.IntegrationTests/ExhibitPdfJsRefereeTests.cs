using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>M09's case file as one volume held to pdf.js: its bookmarks and its links open the pages they did before separators moved them.</summary>
[Collection(PdfJsRefereeCollection.Name)]
public class ExhibitPdfJsRefereeTests(PdfJsRefereeContainer container, RefereeOutput output)
{
    [Fact]
    public async Task The_navigation_of_a_volume_resolves_after_separators_are_inserted()
    {
        Assert.SkipWhen(container.Unavailable is not null, container.Unavailable ?? string.Empty);
        var (before, after) = (output.PathOf("exhibits-pdfjs-before.pdf"), output.PathOf("exhibits-pdfjs-after.pdf"));
        IReadOnlyList<PdfStampedPiece> stamped = [];
        ExhibitSet.AsVolume(
            (document, pieces) =>
            {
                _ = document.Save(after);
                stamped = pieces;
            },
            unstamped: document => document.Save(before));

        var views = await new PdfJsReferee(container).NavigationAsync(before, after);

        // Where each page of the volume went, from the first piece to the last.
        var moved = stamped.Reverse().SelectMany(piece => piece.Pages).Select(page => (int?)page.Value).ToArray();
        views[0].Outline.Should().NotBeEmpty().And.Contain(bookmark => bookmark.Page != null);
        views[1].Outline.Should().Equal(views[0].Outline.Select(bookmark => bookmark with { Page = Moved(bookmark.Page) }));
        moved.Select(page => views[1].Links[page!.Value]).Should().BeEquivalentTo(
            views[0].Links.Select(links => links.Select(link => link with { Page = Moved(link.Page) })), options => options.WithStrictOrdering());
        views[0].Links.SelectMany(links => links).Should().Contain(link => link.Page != null);

        int? Moved(int? page) => page is { } index ? moved[index] : null;
    }
}
