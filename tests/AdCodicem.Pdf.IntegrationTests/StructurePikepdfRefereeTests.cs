namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M06's ninth slice held to pikepdf: in the volume of <see cref="TaggedVolume"/>, every marked-content identifier its parts'
/// content streams hold is there, and each one a part's structure tree reached, from the element its parent tree names, is
/// reached once in the volume, from the element the volume's parent tree names.
/// </summary>
/// <remarks>
/// An identifier a part's tree did not reach stays unreached, its element kept: the German chapter's parent tree names, for
/// one, a figure no element of its tree holds, which the merge writes outside the tree as the chapter holds it.
/// </remarks>
[Collection(PythonRefereeCollection.Name)]
public class StructurePikepdfRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    private readonly PikepdfReferee _pikepdf = new(referee);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Every_marked_content_identifier_of_the_merged_volume_is_reached_once(bool paged)
    {
        // Given page by page, each page a part, a document's elements are written once for each part whose pages hold them,
        // from one reading of its structure: what a part reached is reached from one of them, once.
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var volume = output.PathOf(paged ? "tagged-volume-paged-walk.pdf" : "tagged-volume-walk.pdf");
        TaggedVolume.Write(volume, paged);
        var (marked, unnamed, unreached) = (0, 0, 0);

        foreach (var file in TaggedVolume.Files)
        {
            var part = await _pikepdf.MarkedContentAsync(file);
            (marked, unnamed, unreached) = (marked + part.Marked, unnamed + part.Unnamed.Count, unreached + part.Unreached.Count);
            part.Twice.Should().BeEmpty(file);
        }

        var merged = await _pikepdf.MarkedContentAsync(volume);

        merged.Warnings.Should().BeEmpty();
        merged.Marked.Should().Be(marked, "every page's content is copied");
        merged.Unnamed.Count.Should().Be(unnamed, $"what a part's parent tree named, the volume's names: {string.Join("; ", merged.Unnamed)}");
        merged.Unreached.Count.Should().Be(unreached, $"what a part's tree reached, the volume's reaches: {string.Join("; ", merged.Unreached)}");
        merged.Twice.Should().BeEmpty();
    }
}
