using System.Globalization;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M07's page operations on the corpus, the parts they start from or give read by independent tools: here, scans collated from
/// the fronts and the reversed backs qpdf takes out of them.
/// </summary>
[Collection(RefereeCollection.Name)]
public partial class CorpusSplitTests(RefereeContainer referee, PdfJsRefereeContainer viewer, RefereeOutput output) : IClassFixture<PdfJsRefereeContainer>
{
    [Theory]
    [InlineData("vendor/us-federal/finereader8-frb-sr0115-examiner-guidance.pdf", 4)]
    [InlineData("vendor/us-federal/acrobat3-import-irs-1040-1988-scan.pdf", 2)]
    public async Task Collating_fronts_and_reversed_backs_restores_the_scan(string file, int count)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        var name = Path.GetFileNameWithoutExtension(file);
        var fronts = await DeriveAsync(file, $"collated-{name}-fronts.pdf", Enumerable.Range(1, count).Where(page => page % 2 != 0));
        var backs = await DeriveAsync(file, $"collated-{name}-backs.pdf", Enumerable.Range(1, count).Where(page => page % 2 == 0).Reverse());
        var assembler = new PdfAssembler(new PdfAssemblyOptions { PageOrder = PdfPageOrder.Duplex() });
        var written = output.PathOf($"collated-{name}.pdf");

        using (var stream = File.Create(written))
        {
            var report = assembler.Write(assembler.Analyze([PdfAssemblyPart.FromFile(fronts), PdfAssemblyPart.FromFile(backs)], cancellationToken: token), stream, cancellationToken: token);
            report.Count(PdfOperationCode.PageCountsUneven).Should().Be(0);
        }

        using var original = new PdfReader().Open(Corpus.PathOf(file), cancellationToken: token);
        using var collated = new PdfReader().Open(written, cancellationToken: token);
        original.Pages.Count.Should().Be(count);
        collated.Pages.Count.Should().Be(count);

        for (var page = 0; page < count; page++)
        {
            var expected = Images(original.Pages[(PdfPageIndex)page]);
            expected.Should().NotBeEmpty("each page is a scan");
            Images(collated.Pages[(PdfPageIndex)page]).Should().Equal(expected, $"page {page + 1} is the scan's, its image's bytes untouched");
        }

        var (exitCode, stdout, stderr) = await referee.RunAsync("qpdf", "--check", $"{RefereeOutput.MountPoint}/{Path.GetFileName(written)}");
        exitCode.Should().Be(0, stdout + stderr);
    }

    /// <summary>Has qpdf write pages <paramref name="pages"/> of <paramref name="file"/>, in order, their streams as they are.</summary>
    private async Task<string> DeriveAsync(string file, string name, IEnumerable<int> pages)
    {
        var selection = string.Join(',', pages.Select(page => page.ToString(CultureInfo.InvariantCulture)));
        var (exitCode, stdout, stderr) = await referee.RunAsync(
            "qpdf", "--stream-data=preserve", RefereeContainer.PathInContainer(file), "--pages", ".", selection, "--", $"{RefereeOutput.MountPoint}/{name}");
        exitCode.Should().BeOneOf([0, 3], stdout + stderr);
        return output.PathOf(name);
    }

    /// <summary>The bytes, as they are stored, of each image <paramref name="page"/>'s resources name, by its name.</summary>
    private static List<string> Images(PdfPage page)
    {
        var images = new List<string>();

        if (page.Resources?.Get(PdfName.Get("XObject")) is PdfDictionary objects)
        {
            foreach (var (name, _) in objects)
            {
                if (objects.Get(name) is PdfStream stream && stream.Dictionary.GetName(PdfName.Get("Subtype"))?.Value == "Image")
                {
                    images.Add($"{name.Value}: {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream.GetRawBytes().Span))}");
                }
            }
        }

        images.Sort(StringComparer.Ordinal);
        return images;
    }
}
