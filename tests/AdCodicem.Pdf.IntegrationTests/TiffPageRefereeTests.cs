using System.Globalization;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// The pages made of the corpus's TIFF files (#1119) held to two independent tools: poppler renders each page as Pillow
/// decodes the frame it was made of, the way up its orientation asks.
/// </summary>
[Collection(PythonRefereeCollection.Name)]
public class TiffPageRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    /// <summary>The pixels averaged, what is left is a renderer's own rounding; a page left blank or of noise is past 6.</summary>
    private const double Rounding = 3;

    /// <summary>Poppler and Pillow turn inks into red, green and blue by formulas of their own.</summary>
    private const double Inks = 12;

    [Fact]
    public async Task Poppler_shows_each_page_as_pillow_decodes_its_frame()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var assembler = new PdfAssembler();
        var shown = new List<(string File, int Frame, string Page)>();
        var inks = new List<bool>();

        foreach (var file in Corpus.Files.Where(file => file.Format == "tiff" && !file.Features.Contains("bigtiff") && !file.Features.Contains("separate-planes")))
        {
            var name = Path.GetFileNameWithoutExtension(file.File);
            var path = output.PathOf($"{name}.pdf");
            var plan = assembler.Analyze([PdfAssemblyPart.FromImage(Corpus.PathOf(file.File), image => image.KeepTrueSize())], cancellationToken: TestContext.Current.CancellationToken);
            PdfOperationReport report;

            await using (var written = File.Create(path))
            {
                report = assembler.Write(plan, written, cancellationToken: TestContext.Current.CancellationToken);
            }

            // Every frame of the corpus that becomes a page is at 300 dots an inch.
            var (code, _, errors) = await referee.RunAsync("pdftoppm", "-r", "300", referee.Map(path), $"{RefereeOutput.MountPoint}/{name}");
            (code, errors).Should().Be((0, string.Empty), file.File);
            var frames = Enumerable.Range(0, file.Expect.Image!.Frames!.Length).Where(frame => file.Expect.Image.Frames[frame].Mode != "L" || !file.Features.Contains("reduced-resolution-frame")).ToList();
            report.Entries.Any(entry => entry.Code == PdfOperationCode.ImageFramesSkipped).Should().Be(frames.Count < file.Expect.Image.Frames.Length, file.File);

            for (var page = 0; page < frames.Count; page++)
            {
                shown.Add((file.File, frames[page], output.PathOf(string.Create(CultureInfo.InvariantCulture, $"{name}-{page + 1}.ppm"))));
                inks.Add(file.Expect.Image.Frames[frames[page]].Mode == "CMYK");
            }
        }

        var differences = await new PillowReferee(referee, output).DifferencesFromPagesAsync(shown);

        differences.Should().HaveSameCount(shown);
        foreach (var ((file, frame, _), ink, difference) in shown.Zip(inks, differences))
        {
            difference.Should().BeLessThan(ink ? Inks : Rounding, $"frame {frame} of {file} shows as it decodes");
        }
    }
}
