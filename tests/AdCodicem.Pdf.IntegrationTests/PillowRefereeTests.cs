namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Holds what the manifest expects of each image file to what Pillow, at the version the referees pin, reads in it, and the
/// photographs of every orientation to the one picture they show once upright.
/// </summary>
[Collection(PythonRefereeCollection.Name)]
public class PillowRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    /// <summary>JPEG at these files' quality moves a channel by one level or two on average; a wrong turn, by dozens.</summary>
    private const double LossOfAJpeg = 4;

    private readonly PillowReferee _pillow = new(referee, output);

    [Fact]
    public async Task Every_image_file_holds_the_frames_the_manifest_expects()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var images = Corpus.Files.Where(file => file.Expect.Image is not null).ToList();
        images.Select(image => image.Format).Distinct().Should().BeEquivalentTo("jpeg", "png", "tiff", "jp2");

        var read = await _pillow.FramesAsync([.. images.Select(image => image.File)]);

        read.Should().HaveSameCount(images);
        foreach (var (image, frames) in images.Zip(read))
        {
            frames.Should().BeEquivalentTo(
                image.Expect.Image!.Frames,
                options => options.WithStrictOrdering().Using<double>(context => context.Subject.Should().BeApproximately(context.Expectation, 0.0001))
                    .WhenTypeIs<double>(),
                $"Pillow reads {image.File}");
        }
    }

    [Fact]
    public async Task The_photographs_of_every_orientation_show_one_picture_once_upright()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        string[] photographs = [.. Corpus.Files
            .Where(file => file.Format == "jpeg" && file.File.StartsWith("documents/scan/pillow-photo-", StringComparison.Ordinal) && file.Features.Contains("exif-orientation"))
            .Select(file => file.File)];
        photographs.Should().HaveCount(16, "eight orientations are stored with a JFIF density and without");

        var differences = await _pillow.DifferencesOnceUprightAsync(photographs);

        differences.Should().HaveCount(15).And.OnlyContain(difference => difference < LossOfAJpeg);
    }
}
