namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M06's ninth slice held to pikepdf: in the volume of <see cref="TaggedVolume"/>, every marked-content identifier its parts'
/// content streams hold is there, and each one a part's structure tree reached, from the element its parent tree names, is
/// reached once in the volume, from the element the volume's parent tree names.
/// </summary>
/// <remarks>
/// An identifier a part's tree did not reach stays unreached: the German chapter's parent tree names, for one, a figure no
/// element holds, which the merge leaves out with the rest of what the tree does not reach, its entry written as null.
/// </remarks>
[Collection(PythonRefereeCollection.Name)]
public class StructurePikepdfRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    private readonly PikepdfReferee _pikepdf = new(referee);

    [Fact]
    public async Task Every_marked_content_identifier_of_the_merged_volume_is_reached_once()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var volume = output.PathOf("tagged-volume-walk.pdf");
        TaggedVolume.Write(volume);
        var (marked, lost) = (0, 0);

        foreach (var file in TaggedVolume.Files)
        {
            var part = await _pikepdf.MarkedContentAsync(file);
            (marked, lost) = (marked + part.Marked, lost + part.Unnamed.Count + part.Unreached.Count);
            part.Twice.Should().BeEmpty(file);
        }

        var merged = await _pikepdf.MarkedContentAsync(volume);

        merged.Warnings.Should().BeEmpty();
        merged.Marked.Should().Be(marked, "every page's content is copied");
        merged.Unreached.Should().BeEmpty("the volume's parent tree names only elements its tree reaches");
        merged.Unnamed.Count.Should().Be(lost, $"what a part's tree reached, the volume's reaches: {string.Join("; ", merged.Unnamed)}");
        merged.Twice.Should().BeEmpty();
    }
}
