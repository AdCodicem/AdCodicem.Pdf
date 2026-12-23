using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// The pages made of PNG files (#1120) rendered by poppler's <c>pdftoppm</c> and held to Pillow's decoding of the files, the
/// corpus's of every color type, depth, interlacing and transparency: what a reader shows is the image. The document they make
/// passes <c>qpdf --check</c>.
/// </summary>
[Collection(PythonRefereeCollection.Name)]
public class PngPageRefereeTests(PythonRefereeContainer python, RefereeContainer commands, RefereeOutput output) : IClassFixture<RefereeContainer>
{
    /// <summary>How many points a pixel of an image takes on its page: a page is three points wide at least, an image a pixel.</summary>
    private const int Points = 4;

    /// <summary>The files whose pixels are not square, which their pages draw as they are meant and Pillow does not.</summary>
    private static readonly string[] Stretched = ["vendor/pngsuite/cdfn2c08.png", "vendor/pngsuite/cdhn2c08.png"];

    private readonly PillowReferee _pillow = new(python, output);

    [Fact]
    public async Task Pdftoppm_shows_each_png_as_pillow_decodes_it()
    {
        Assert.SkipWhen(python.Unavailable is not null, python.Unavailable ?? string.Empty);
        Assert.SkipWhen(commands.Unavailable is not null, commands.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        var files = Corpus.Files.Where(file => file is { Format: "png", Expect.Image.Frames: not null } && !Stretched.Contains(file.File)).ToList();
        var path = output.PathOf("pages-png.pdf");
        var assembler = new PdfAssembler();
        var plan = assembler.Analyze([.. files.Select(Part)], cancellationToken: token);

        await using (var file = File.Create(path))
        {
            _ = assembler.Write(plan, file, cancellationToken: token);
        }

        var (check, stdout, stderr) = await commands.RunAsync("qpdf", "--check", commands.Map(path));
        (check, stderr).Should().Be((0, string.Empty), stdout);
        var resolution = (72 * PillowReferee.Scale / Points).ToString(CultureInfo.InvariantCulture);
        var (code, _, errors) = await commands.RunAsync("pdftoppm", "-r", resolution, commands.Map(path), $"{RefereeOutput.MountPoint}/pages-png");
        (code, errors).Should().Be((0, string.Empty));

        var renderings = files.Select((file, i) => (file.File, output.PathOf(string.Create(CultureInfo.InvariantCulture, $"pages-png-{i + 1:D3}.ppm"))));
        var differences = await _pillow.DifferencesOnceRenderedAsync(renderings);

        files.Should().HaveCount(157);

        // One level is what an ICC profile's transform, and an opacity laid on white, round differently.
        files.Zip(differences).Where(pair => pair.Second is not <= 1).Select(pair => $"{pair.First.File}: {pair.Second}").Should().BeEmpty();
    }

    /// <summary>Makes a part whose page is the image upright, <see cref="Points"/> to a pixel.</summary>
    private static PdfAssemblyPart Part(CorpusDocument file)
    {
        var frame = file.Expect.Image!.Frames![0];
        var (width, height) = frame.Orientation >= 5 ? (frame.Height, frame.Width) : (frame.Width, frame.Height);

        return PdfAssemblyPart.FromImage(Corpus.PathOf(file.File), new PdfImagePageOptions { PageSize = PdfImagePageSize.Fit(new PdfRectangle(0, 0, width * Points, height * Points)) });
    }
}
