using System.Globalization;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M06's fourth slice held to pdf.js: in each volume of <see cref="AssemblyVolumes"/>, merged by the library, every
/// bookmark and link of every part, as pdf.js resolves it — <c>getOutline</c>, <c>getDestination</c>,
/// <c>getPageIndex</c> —, opens the page its source opened, shifted by the part's offset.
/// </summary>
/// <remarks>
/// The volumes are written first, then read in one run of the referee, sources and volumes together: starting Node and
/// loading pdf.js costs more than reading a document.
/// </remarks>
[Collection(PdfJsRefereeCollection.Name)]
public class DestinationPdfJsRefereeTests(PdfJsRefereeContainer referee, RefereeOutput output)
{
    private readonly PdfJsReferee _pdfjs = new(referee);

    [Fact]
    public async Task Pdfjs_resolves_every_link_and_bookmark_of_the_merged_volumes_to_its_page()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        IReadOnlyList<string>[] volumes = [AssemblyVolumes.Contract, AssemblyVolumes.Colliding, AssemblyVolumes.Outlined];
        var paths = new List<string>();

        for (var index = 0; index < volumes.Length; index++)
        {
            paths.AddRange(volumes[index]);
            paths.Add(AssemblyVolumeWriter.Merge(volumes[index], output.PathOf(string.Create(CultureInfo.InvariantCulture, $"destinations-pdfjs-volume-{index}.pdf"))));
        }

        var views = await _pdfjs.NavigationAsync([.. paths]);
        var faults = new List<string>();
        var next = 0;

        foreach (var volume in volumes)
        {
            var parts = views.Skip(next).Take(volume.Count).ToList();
            var merged = views[next + volume.Count];
            next += volume.Count + 1;

            foreach (var fault in NavigationView.Faults(merged, parts))
            {
                faults.Add($"{volume[0]}'s volume: {fault}");
            }
        }

        faults.Should().BeEmpty();
    }
}
