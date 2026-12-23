using System.Buffers.Binary;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Images;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The image containers' targets of the mutation campaign (<see cref="FuzzingTests"/>), one a format: a mutant either becomes a
/// page, whose document reads without a repair, or is refused as an image, inside the same budgets.
/// </summary>
/// <remarks>
/// The seeds are small files made here, each marker and box the parsers read among them, so that a mutation falls in a header
/// more often than not: a photograph's bytes are nearly all coded data, which no parser reads.
/// </remarks>
public sealed class FuzzingImageTests
{
    /// <summary>How many mutants of one seed a commit makes for each one of a document's: an image's cost a few microseconds each.</summary>
    private const int Share = 10;

    private static readonly byte[][] Jpegs =
    [
        ImageFiles.Jpeg(600, 300, 3, ImageFiles.Jfif(1, 100, 100, thumbnail: 2), ImageFiles.Exif(6, (72, 1), (72, 1), 2), ImageFiles.IccSegment(1, 2, ImageFiles.Icc("RGB")[..90]), ImageFiles.IccSegment(2, 2, ImageFiles.Icc("RGB")[90..]), ImageFiles.Segment(0xFE, 65, 66)),
        ImageFiles.Jpeg(600, 300, 4, ImageFiles.Exif(3, (300, 1), (300, 1), 2, little: true), ImageFiles.Adobe(2), ImageFiles.IccSegment(1, 1, ImageFiles.Icc("CMYK", "prtr", 4, 0x20))),
        ImageFiles.JpegOf(ImageFiles.Frame(600, 300, 3, 0xC2, names: "RGB"), ImageFiles.Segment(0xC4, 0, 1), ImageFiles.Segment(0xDA, 1, 1, 0, 0, 63, 0), [1, 2, 0xFF, 0, 0xFF, 0xD1], ImageFiles.Segment(0xE1, 1, 2)),
    ];

    private static readonly byte[][] Jpeg2000s =
    [
        ImageFiles.Jp2(
            [ImageFiles.Colors(16), ImageFiles.Box("cdef", 0, 1, 0, 3, 0, 1, 0, 0), ImageFiles.Resolutions(("resd", 2835, 2835, 0), ("resc", 5669, 5669, 0))],
            ImageFiles.Box("xml ", 65, 66), ImageFiles.Box("jp2c", ImageFiles.Codestream(600, 300, 4, 0, ImageFiles.Segment(0x64, 0, 1, 65), ImageFiles.Segment(0x5C, 1, 2, 3))), ImageFiles.Box("uuid", new byte[20])),
        ImageFiles.Codestream(600, 300, 3, 0x4000, ImageFiles.Segment(0x64, 0, 1, 65)),
    ];

    private static readonly byte[][] Pngs =
    [
        PngFiles.File(13, 11, 8, 2, PngFiles.Samples(13, 11, 8, 2), false, PngFiles.Profile(ImageFiles.Icc("RGB")), PngFiles.PhysicalSize(2835, 2835, 1), PngFiles.Chunk("tRNS", new byte[6]), PngFiles.Chunk("tEXt", [65, 0, 66])),
        PngFiles.File(13, 11, 4, 3, PngFiles.Samples(13, 11, 4, 3), true, PngFiles.Chunk("PLTE", new byte[48]), PngFiles.Chunk("tRNS", [0, 128, 255])),
        PngFiles.File(13, 11, 16, 6, PngFiles.Samples(13, 11, 16, 6), true, PngFiles.Chunk("eXIf", ImageFiles.Exif(6)[10..])),
        PngFiles.File(13, 11, 8, 4, PngFiles.Samples(13, 11, 8, 4), false, PngFiles.Chunk("gAMA", new byte[4])),
    ];

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void A_mutated_jpeg_file_becomes_a_sound_page_or_is_refused(int seedFile) => Fuzz(Jpegs[seedFile], $"JPEG {seedFile}");

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void A_mutated_jpeg_2000_file_becomes_a_sound_page_or_is_refused(int seedFile) => Fuzz(Jpeg2000s[seedFile], $"JPEG 2000 {seedFile}");

    /// <summary>Its checksums are made again: a mutant whose header's disagrees is refused at once.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void A_mutated_png_file_becomes_a_sound_page_or_is_refused(int seedFile) => Fuzz(Pngs[seedFile], $"PNG {seedFile}", mutated => Checked(mutated), encodedAgain: true);

    /// <summary>Gives each chunk of <paramref name="png"/> the checksum of what it holds, as far as its lengths lead.</summary>
    private static byte[] Checked(byte[] png)
    {
        for (long at = 8; at + 12 <= png.Length;)
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan((int)at));

            if (at + 12 + length > png.Length)
            {
                break;
            }

            BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan((int)(at + 8 + length)), PngFiles.Crc32(png.AsSpan((int)at + 4, (int)length + 4)));
            at += 12 + length;
        }

        return png;
    }

    private static void Fuzz(byte[] original, string name, Func<byte[], byte[]>? repair = null, bool encodedAgain = false)
    {
        var (made, refused) = (0, 0);

        // A header that asks for many blank rows is a time to wait, not a defect to look for.
        var limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 4 * 1024 * 1024 };

        for (var seed = 0; seed < FuzzingTests.Iterations * Share; seed++)
        {
            var mutated = Mutate(original, seed);

            if (seed % 8 != 0 && repair is not null)
            {
                mutated = repair(mutated);
            }

            var options = PdfImagePageOptions.Default with { Metadata = seed % 2 == 0 ? PdfImageMetadataPolicy.Keep : PdfImageMetadataPolicy.Strip };

            FuzzingTests.Survives(
                () =>
                {
                    try
                    {
                        using var image = ImageDocument.Open(PdfImageSource.FromStream(() => new MemoryStream(mutated)), options, limits, default).Document;
                        var stream = ImagePage.ImageOf(image.Pages[(PdfPageIndex)0]);
                        var data = stream.GetRawBytes().Length;
                        _ = stream.Dictionary.GetStream(PdfName.Get("SMask"))?.GetRawBytes();

                        if (image.Diagnostics.Count != 0 || image.Pages.Count != 1 || data == 0 || (data > mutated.Length && !encodedAgain))
                        {
                            throw new InvalidOperationException($"the document around the image is not sound: {string.Join("; ", image.Diagnostics)}");
                        }

                        _ = image.Save(Stream.Null);
                        made++;
                    }
                    catch (Exception refusal) when (refusal is PdfImageException || (encodedAgain && refusal is PdfLimitExceededException))
                    {
                        refused++;
                    }
                },
                mutated,
                $"{name}, seed {seed}",
                allowTypedExceptions: false);
        }

        made.Should().BePositive($"some mutants of {name} are still images");
        refused.Should().BePositive($"some mutants of {name} are none");
    }

    /// <summary>
    /// Mutates a file whose fields are binary: bits flipped, bytes set to the values that begin markers and overflow lengths, a
    /// tail cut, a stretch overwritten, removed or repeated.
    /// </summary>
    private static byte[] Mutate(byte[] original, int seed)
    {
        var random = new Random(seed);
        var mutated = (byte[])original.Clone();
        var start = random.Next(original.Length);
        var length = Math.Min(original.Length - start, 1 + random.Next(32));

        switch (seed / 2 % 6)
        {
            case 0:
                for (var i = 0; i <= random.Next(8); i++)
                {
                    mutated[random.Next(mutated.Length)] ^= (byte)(1 << random.Next(8));
                }

                return mutated;
            case 1:
                for (var i = 0; i <= random.Next(4); i++)
                {
                    mutated[random.Next(mutated.Length)] = (byte)(random.Next(4) switch { 0 => 0, 1 => 0xFF, 2 => 0x7F, _ => 1 });
                }

                return mutated;
            case 2:
                return mutated[..start];
            case 3:
                random.NextBytes(mutated.AsSpan(start, length));
                return mutated;
            case 4:
                return [.. mutated[..start], .. mutated[(start + length)..]];
            default:
                return [.. mutated[..(start + length)], .. mutated[start..]];
        }
    }
}
