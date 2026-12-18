using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// The insertion in place (#1038) held to pikepdf: in the German chapter of <see cref="TaggedVolume"/>, the invoice inserted
/// between its pages and the form after its last, every marked-content identifier the three documents' content streams hold is
/// there, and each one a document's structure tree reached is reached once, from the element the parent tree names — saved as a
/// full rewrite or as an incremental update.
/// </summary>
[Collection(PythonRefereeCollection.Name)]
public class PageInsertPikepdfRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    private readonly PikepdfReferee _pikepdf = new(referee);

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public async Task Every_marked_content_identifier_of_the_pages_inserted_in_place_is_reached_once(PdfSaveMode mode)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var edited = output.PathOf($"tagged-insertion-walk-{mode}.pdf");
        TaggedVolume.InsertInPlace(edited, mode);
        var (marked, unnamed, unreached) = (0, 0, 0);

        foreach (var file in TaggedVolume.Files)
        {
            var document = await _pikepdf.MarkedContentAsync(file);
            (marked, unnamed, unreached) = (marked + document.Marked, unnamed + document.Unnamed.Count, unreached + document.Unreached.Count);
        }

        var walked = await _pikepdf.MarkedContentAsync(edited);

        walked.Warnings.Should().BeEmpty();
        walked.Marked.Should().Be(marked, "every page's content is there");
        walked.Unnamed.Count.Should().Be(unnamed, $"what a document's parent tree named, the edited one's names: {string.Join("; ", walked.Unnamed)}");
        walked.Unreached.Count.Should().Be(unreached, $"what a document's tree reached, the edited one's reaches: {string.Join("; ", walked.Unreached)}");
        walked.Twice.Should().BeEmpty();
    }
}
