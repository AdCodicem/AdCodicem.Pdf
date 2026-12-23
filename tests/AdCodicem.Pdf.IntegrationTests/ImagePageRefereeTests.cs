using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// The pages made of images (#1118) held to qpdf and poppler: a volume of every JPEG, and one of every JPEG 2000 image, the
/// committed corpus holds passes <c>qpdf --check</c>, <c>pdfimages</c> lists each image at its size and its resolution and
/// gives the file back byte for byte, and <c>pdftoppm</c> shows each EXIF orientation the way up it asks.
/// </summary>
[Collection(RefereeCollection.Name)]
public class ImagePageRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    /// <summary>A JPEG of the corpus small enough to compare its pixels: 200 by 139, 72 dots an inch.</summary>
    private const string Photograph = "vendor/opf-format-corpus/distiller952-pscript5-kb-pdf-risk-inventory.pdf";

    private static readonly PdfImagePageOptions TrueSize = new() { PageSize = PdfImagePageSize.TrueSize };

    [Theory]
    [InlineData("DCTDecode", "jpeg", "jpg")]
    [InlineData("JPXDecode", "jpx", "jp2")]
    public async Task Pdfimages_gives_back_every_image_of_a_volume_byte_for_byte_at_its_size_and_resolution(string filter, string encoding, string extension)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var images = Corpus.PathsWhere(document => document.Origin != "remote" && !document.Expect.Encrypted)
            .SelectMany(file => EmbeddedImages.Of(file, filter)).ToList();
        var name = $"images-{encoding}";
        var path = output.PathOf($"{name}.pdf");

        // An image the corpus holds twice is written once, and listed under each page that shows it.
        var report = await WriteAsync(path, images.Select(image => PdfAssemblyPart.FromImage(() => new MemoryStream(image.Bytes), TrueSize)));

        await CheckAsync(path);
        var (_, listing, listed) = await referee.RunAsync("pdfimages", "-list", referee.Map(path));
        listed.Should().BeEmpty();
        var rows = listing.Split('\n', StringSplitOptions.RemoveEmptyEntries).Skip(2)
            .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToList();
        rows.Should().HaveSameCount(images);
        var assumed = report.Entries.Where(entry => entry.Code == PdfOperationCode.ImageResolutionAssumed).Select(entry => entry.Part!.Value).ToHashSet();

        var (code, _, errors) = await referee.RunAsync("pdfimages", "-all", referee.Map(path), $"{RefereeOutput.MountPoint}/{name}");
        (code, errors).Should().Be((0, string.Empty));

        for (var i = 0; i < images.Count; i++)
        {
            var (image, row) = (images[i], rows[i]);
            var file = output.PathOf(string.Create(CultureInfo.InvariantCulture, $"{name}-{i:D3}.{extension}"));
            (await File.ReadAllBytesAsync(file, TestContext.Current.CancellationToken)).AsSpan().SequenceEqual(image.Bytes).Should().BeTrue($"{image.Name} comes back byte for byte");
            (row[0], row[2], row[8]).Should().Be(((i + 1).ToString(CultureInfo.InvariantCulture), "image", encoding), image.Name);
            row[3].Should().Be(image.Width!.Value.ToString(CultureInfo.InvariantCulture), image.Name);

            if (JfifDensity(image.Bytes) is { } density)
            {
                assumed.Should().NotContain(i, $"{image.Name} states {density} dots an inch");
                double.Parse(row[12], CultureInfo.InvariantCulture).Should().BeApproximately(density, 1 + (density / 100), image.Name);
            }
            else if (assumed.Contains(i))
            {
                double.Parse(row[12], CultureInfo.InvariantCulture).Should().BeApproximately(96, 2, image.Name);
            }
        }
    }

    [Fact]
    public async Task Pdftoppm_shows_each_exif_orientation_the_way_up_it_asks()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        // The photograph rendered at its own 72 dots an inch: a pixel of the page for a pixel of the image.
        var photograph = EmbeddedImages.Of(Photograph, "DCTDecode").Single().Bytes;
        var path = output.PathOf("images-orientations.pdf");
        _ = await WriteAsync(path, Enumerable.Range(1, 8)
            .Select(orientation => PdfAssemblyPart.FromImage(() => new MemoryStream(ImageFiles.WithSegments(photograph, ImageFiles.Exif(orientation))), TrueSize)));

        await CheckAsync(path);
        var (code, _, errors) = await referee.RunAsync("pdftoppm", "-r", "72", referee.Map(path), $"{RefereeOutput.MountPoint}/images-orientation");
        (code, errors).Should().Be((0, string.Empty));
        var upright = Pixels.Read(await File.ReadAllBytesAsync(output.PathOf("images-orientation-1.ppm"), TestContext.Current.CancellationToken));

        for (var orientation = 1; orientation <= 8; orientation++)
        {
            var shown = Pixels.Read(await File.ReadAllBytesAsync(output.PathOf($"images-orientation-{orientation}.ppm"), TestContext.Current.CancellationToken));

            (shown.Width, shown.Height).Should().Be(orientation >= 5 ? (upright.Height, upright.Width) : (upright.Width, upright.Height));

            // A renderer may shift a mirrored image by a part of a pixel: the orientation asked for is the one the page is far
            // nearer to than to any other.
            var asked = Difference(upright, shown, orientation);
            asked.Should().BeLessThan(6, $"orientation {orientation} is the upright picture turned or mirrored");

            foreach (var other in Enumerable.Range(1, 8).Where(other => other != orientation && other >= 5 == orientation >= 5))
            {
                Difference(upright, shown, other).Should().BeGreaterThan(3 * Math.Max(asked, 1), $"orientation {orientation} is not {other}");
            }
        }
    }

    private static async Task<PdfOperationReport> WriteAsync(string path, IEnumerable<PdfAssemblyPart> parts)
    {
        var assembler = new PdfAssembler();
        await using var file = File.Create(path);
        return assembler.Write(assembler.Analyze([.. parts]), file);
    }

    private async Task CheckAsync(string path)
    {
        var (code, stdout, stderr) = await referee.RunAsync("qpdf", "--check", referee.Map(path));
        code.Should().Be(0, $"{stdout}{stderr}");
        stderr.Should().BeEmpty();
    }

    /// <summary>Gives the columns an inch a JFIF file states, read at the place its first segment puts them; null for another file.</summary>
    private static double? JfifDensity(ReadOnlySpan<byte> file)
    {
        if (file[2] != 0xFF || file[3] != 0xE0 || !file[6..].StartsWith("JFIF\0"u8))
        {
            return null;
        }

        var density = BinaryPrimitives.ReadUInt16BigEndian(file[14..]) * (file[13] switch { 1 => 1, 2 => 2.54, _ => 0 });
        return density is >= 10 and <= 20_000 ? density : null;
    }

    /// <summary>
    /// Gives the mean difference of a component between <paramref name="shown"/> and <paramref name="upright"/> shown under
    /// <paramref name="orientation"/>: where EXIF puts each stored row and column.
    /// </summary>
    private static double Difference(Pixels upright, Pixels shown, int orientation)
    {
        var total = 0L;

        for (var row = 0; row < upright.Height; row++)
        {
            for (var column = 0; column < upright.Width; column++)
            {
                var (right, bottom) = (upright.Width - 1 - column, upright.Height - 1 - row);
                var (x, y) = orientation switch
                {
                    2 => (right, row),
                    3 => (right, bottom),
                    4 => (column, bottom),
                    5 => (row, column),
                    6 => (bottom, column),
                    7 => (bottom, right),
                    8 => (row, right),
                    _ => (column, row),
                };

                for (var component = 0; component < 3; component++)
                {
                    total += Math.Abs(upright.At(column, row, component) - shown.At(x, y, component));
                }
            }
        }

        return (double)total / (upright.Width * upright.Height * 3);
    }

    /// <summary>A binary PPM picture, 8 bits a component.</summary>
    private sealed record Pixels(int Width, int Height, ReadOnlyMemory<byte> Data)
    {
        public int At(int x, int y, int component) => Data.Span[(((y * Width) + x) * 3) + component];

        public static Pixels Read(byte[] file)
        {
            var fields = Encoding.ASCII.GetString(file, 0, Math.Min(file.Length, 40)).Split('\n');
            var size = fields[1].Split(' ');
            fields[0].Should().Be("P6");
            fields[2].Should().Be("255");
            return new Pixels(int.Parse(size[0], CultureInfo.InvariantCulture), int.Parse(size[1], CultureInfo.InvariantCulture), file.AsMemory(fields[0].Length + fields[1].Length + fields[2].Length + 3));
        }
    }
}
