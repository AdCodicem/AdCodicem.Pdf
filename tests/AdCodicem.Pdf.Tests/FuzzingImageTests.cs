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

    private static readonly byte[][] Tiffs = [Scan(), Samples(), Photograph()];

    /// <summary>Two pages of faxes in strips, the smaller copy of one between them, their numbers least significant byte first.</summary>
    private static byte[] Scan()
    {
        var file = new TiffFile(little: true);

        for (var i = 0; i < 3; i++)
        {
            var at = file.Put(0, 0x1A, 3, 4, 5, 6, 7, 8);
            _ = file.Directory(
                TiffFile.Longs(254, i == 1 ? 1 : 2), TiffFile.Shorts(256, 200), TiffFile.Shorts(257, 60), TiffFile.Shorts(259, i == 0 ? 3 : 4), TiffFile.Shorts(262, i / 2),
                TiffFile.Longs(273, at, at + 3, at), TiffFile.Shorts(274, 6), TiffFile.Shorts(278, 24), TiffFile.Longs(279, 3, 5, 3),
                TiffFile.Fraction(282, 204), TiffFile.Fraction(283, 98), TiffFile.Longs(292, 1), TiffFile.Shorts(296, 2));
        }

        return file.ToArray();
    }

    /// <summary>A palette in tiles of PackBits with bytes that do nothing, then RGB under a predictor with its profile.</summary>
    private static byte[] Samples()
    {
        var file = new TiffFile();
        var at = file.Put(1, 7, 8, 128, 0xFE, 9, 128, 0, 5);
        _ = file.Directory(
            TiffFile.Shorts(256, 40), TiffFile.Shorts(257, 20), TiffFile.Shorts(258, 2), TiffFile.Shorts(259, 32773), TiffFile.Shorts(262, 3),
            TiffFile.Shorts(320, 0, 1, 2, 3, 0, 1, 2, 3, 0, 1, 2, 300), TiffFile.Shorts(322, 32), TiffFile.Shorts(323, 32), TiffFile.Longs(324, at, at + 4), TiffFile.Longs(325, 4, 5));
        at = file.Put(0x78, 0x9C, 3, 4);
        return file.Directory(
            TiffFile.Shorts(256, 40), TiffFile.Shorts(257, 20), TiffFile.Shorts(258, 8, 8, 8), TiffFile.Shorts(259, 8), TiffFile.Shorts(262, 2), TiffFile.Longs(273, at),
            TiffFile.Shorts(277, 3), TiffFile.Longs(279, 4), TiffFile.Shorts(284, 1), TiffFile.Shorts(317, 2), TiffFile.Shorts(339, 1, 1, 1), TiffFile.Bytes(34675, ImageFiles.Icc("RGB"))).ToArray();
    }

    /// <summary>JPEG strips and the tables they share.</summary>
    private static byte[] Photograph()
    {
        var file = new TiffFile();
        var strip = ImageFiles.Jpeg(64, 16, 3, ImageFiles.Segment(0xFE, 65, 66), ImageFiles.Adobe(1));
        var (one, other) = (file.Put(strip), file.Put(strip));
        return file.Directory(
            TiffFile.Shorts(256, 64), TiffFile.Shorts(257, 30), TiffFile.Shorts(258, 8, 8, 8), TiffFile.Shorts(259, 7), TiffFile.Shorts(262, 6), TiffFile.Longs(273, one, other),
            TiffFile.Shorts(277, 3), TiffFile.Shorts(278, 16), TiffFile.Longs(279, strip.Length, strip.Length),
            TiffFile.Bytes(347, [0xFF, 0xD8, .. ImageFiles.Segment(0xDB, 1, 2), 0xFF, 0xD9])).ToArray();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void A_mutated_tiff_file_becomes_sound_pages_or_is_refused(int seedFile) => Fuzz(Tiffs[seedFile], $"TIFF {seedFile}", many: true);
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
    public void A_mutated_png_file_becomes_a_sound_page_or_is_refused(int seedFile) => Fuzz(Pngs[seedFile], $"PNG {seedFile}", repair: Checked, encodedAgain: true);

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

    /// <param name="original">The seed.</param>
    /// <param name="name">What a failure calls it.</param>
    /// <param name="many">Whether it can make several pages, each of several images, which hold bytes of their own: the tables put in a strip, the end of run lengths.</param>
    /// <param name="repair">What makes a mutant one its reader goes on with; null for none.</param>
    /// <param name="encodedAgain">Whether its samples are made again, zeros where the data lacks them, and can be more than the file.</param>
    private static void Fuzz(byte[] original, string name, bool many = false, Func<byte[], byte[]>? repair = null, bool encodedAgain = false)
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
                        var (data, most) = (0L, 0.0);

                        foreach (var page in image.Pages)
                        {
                            var images = page.Resources.GetDictionary(PdfName.XObject)!;
                            foreach (var stream in images.Keys.Select(key => images.GetStream(key)!))
                            {
                                // Samples given plain can be as many as their coding can stand for.
                                var length = stream.GetRawBytes().Length;
                                _ = stream.Dictionary.GetStream(PdfName.Get("SMask"))?.GetRawBytes();
                                data += length;
                                most = Math.Max(most, length / (stream.Dictionary.ContainsKey(PdfName.Filter) ? 1.0 : 4096));
                            }
                        }

                        if (image.Diagnostics.Count != 0 || (image.Pages.Count != 1 && !many) || data == 0 || (most > (many ? 2 : 1) * mutated.Length && !encodedAgain))
                        {
                            throw new InvalidOperationException($"the document around the image is not sound: {string.Join("; ", image.Diagnostics)}");
                        }

                        _ = image.Save(Stream.Null);
                        made++;
                    }
                    catch (Exception refusal) when (refusal is PdfImageException || ((encodedAgain || many) && refusal is PdfLimitExceededException))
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
