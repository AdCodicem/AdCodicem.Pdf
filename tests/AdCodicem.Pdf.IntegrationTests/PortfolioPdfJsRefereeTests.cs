namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M07's twelfth slice held to pdf.js: the volume the corpus's committed portfolio unpacks into lists a bookmark for each
/// folder that gives pages and each member below it, each opening its first page.
/// </summary>
[Collection(PdfJsRefereeCollection.Name)]
public class PortfolioPdfJsRefereeTests(PdfJsRefereeContainer container, RefereeOutput output)
{
    [Fact]
    public async Task Pdf_js_lists_the_folders_and_members_as_bookmarks()
    {
        Assert.SkipWhen(container.Unavailable is not null, container.Unavailable ?? string.Empty);

        var views = await new PdfJsReferee(container).NavigationAsync(UnpackedVolume.Write(output, "portfolio-volume-pdfjs.pdf").Path);

        var outline = views[0].Outline;
        outline.Select(bookmark => (bookmark.Depth, bookmark.Title)).Should().Equal(
            (0, "Pièce n° 1"),
            (1, "Conclusions en demande"),
            (1, "Dispositif"),
            (0, "Pièces"),
            (1, "Pièce n° 2"),
            (1, "Pièce n° 3"),
            (1, "Constat"),
            (2, "Pièce n° 4"));
        outline[0].Page.Should().Be(0);
        outline[3].Page.Should().NotBeNull().And.Be(outline[4].Page, "a folder opens its first member");
        outline[6].Page.Should().NotBeNull().And.Be(outline[7].Page);
        outline.Select(bookmark => bookmark.Page).Should().BeInAscendingOrder();
    }
}
