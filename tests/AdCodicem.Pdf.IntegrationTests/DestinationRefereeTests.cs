using System.Globalization;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M06's fourth slice held to qpdf, through pikepdf: each volume of <see cref="AssemblyVolumes"/>, merged by the library,
/// passes qpdf's check with no more problems than its parts, and every bookmark and link of every part, as qpdf resolves
/// it, opens in the volume the page its source opened, shifted by the part's offset.
/// </summary>
/// <remarks>
/// The volumes are written first, then read in one run of the referee, sources and volumes together: starting the referee
/// costs more than reading a document, and the step's time bound is the project's CPU budget.
/// </remarks>
[Collection(PythonRefereeCollection.Name)]
public class DestinationRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    private readonly PikepdfReferee _pikepdf = new(referee);

    [Fact]
    public async Task Qpdf_resolves_every_link_and_bookmark_of_the_merged_volumes_to_its_page()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        IReadOnlyList<string>[] volumes = [AssemblyVolumes.Contract, AssemblyVolumes.Colliding, AssemblyVolumes.Outlined];
        var paths = new List<string>();

        for (var index = 0; index < volumes.Length; index++)
        {
            paths.AddRange(volumes[index]);
            paths.Add(AssemblyVolumeWriter.Merge(volumes[index], output.PathOf(string.Create(CultureInfo.InvariantCulture, $"destinations-volume-{index}.pdf"))));
        }

        var answers = await _pikepdf.NavigationAsync(paths);
        var faults = new List<string>();
        var next = 0;

        foreach (var volume in volumes)
        {
            var parts = answers.Skip(next).Take(volume.Count).ToList();
            var merged = answers[next + volume.Count];
            var problems = parts.Sum(part => part.Problems);
            next += volume.Count + 1;

            if (merged.Problems > problems)
            {
                faults.Add(string.Create(CultureInfo.InvariantCulture, $"{volume[0]}'s volume: qpdf finds {merged.Problems} problems, {problems} in its parts"));
            }

            if (problems == 0 && merged.Warnings.Count > 0)
            {
                faults.Add($"{volume[0]}'s volume: qpdf repaired it to read it: {string.Join("; ", merged.Warnings)}");
            }

            foreach (var fault in NavigationView.Faults(merged.View, [.. parts.Select(part => part.View)]))
            {
                faults.Add($"{volume[0]}'s volume: {fault}");
            }
        }

        faults.Should().BeEmpty();
    }
}
