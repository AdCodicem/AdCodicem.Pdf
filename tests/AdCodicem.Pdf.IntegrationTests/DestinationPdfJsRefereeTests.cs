using System.Globalization;
using AdCodicem.Pdf.Documents;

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

    [Fact]
    public async Task Pdfjs_opens_each_part_s_own_destination_when_two_parts_name_one_in_two_encodings()
    {
        // One part's tree holds "chapter" in UTF-16BE, the other's in PDFDocEncoding, each linked from its first page: pdf.js
        // reads both as one key, so the merge renames the later and its link follows (#933).
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        string[] keys = ["<FEFF0063006800610070007400650072>", "(chapter)"];
        var paths = new List<string>();
        var sources = new List<PdfDocument>();

        try
        {
            for (var part = 0; part < keys.Length; part++)
            {
                var bytes = new TestPdfBuilder()
                    .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /Names << /Dests << /Names [{keys[part]} [4 0 R /Fit]] >> >> >>")
                    .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>")
                    .WithObject(3, "<< /Type /Page /Parent 2 0 R /Annots [5 0 R] >>")
                    .WithObject(4, "<< /Type /Page /Parent 2 0 R >>")
                    .WithObject(5, $"<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest {keys[part]} >>")
                    .BuildClassic(rootNumber: 1);
                var path = output.PathOf(string.Create(CultureInfo.InvariantCulture, $"destinations-pdfjs-encodings-{part}.pdf"));
                await File.WriteAllBytesAsync(path, bytes, TestContext.Current.CancellationToken);
                paths.Add(path);
                sources.Add(new PdfReader().Open(bytes, cancellationToken: TestContext.Current.CancellationToken));
            }

            var volume = output.PathOf("destinations-pdfjs-encodings-volume.pdf");

            await using (var stream = File.Create(volume))
            {
                _ = PageAssemblyWriter.Write([new(sources[0], [0, 1]), new(sources[1], [0, 1])], stream, null, default);
            }

            paths.Add(volume);
        }
        finally
        {
            foreach (var source in sources)
            {
                source.Dispose();
            }
        }

        var views = await _pdfjs.NavigationAsync([.. paths]);

        views[0].Links[0].Should().Equal([new NavigationLink(1, null)], "pdf.js finds the UTF-16BE key by its text");
        NavigationView.Faults(views[2], [views[0], views[1]]).Should().BeEmpty();
    }
}
