using System.Globalization;
using System.IO.Compression;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M07's acceptance of the pages made of images: the JPEG and JPEG 2000 files the documents of the corpus hold, taken out of
/// them, become a page each with their bytes untouched, and its PNG files one as the milestone's table says.
/// </summary>
/// <remarks>
/// What independent tools say of the documents written — qpdf's <c>--check</c>, poppler's <c>pdfimages</c> — is the integration
/// suite's <c>ImagePageRefereeTests</c>.
/// </remarks>
public class CorpusImagePageTests
{
    private const string PrecinctsFile = "remote/pdfjs/acrobat8-jpx-precincts-issue5475.pdf";
    private const string PlatesFile = "remote/usgs/omnipage-usgs-professional-paper-1-1902.pdf";

    /// <summary>The document whose image dictionary was altered to a height its JPEG does not have.</summary>
    private const string AlteredHeight = "acrobat11-image-conversion-image-height-altered";

    private static readonly PdfImagePageOptions TrueSize = new() { PageSize = PdfImagePageSize.TrueSize };

    /// <summary>The committed documents, encrypted ones excepted until M16.</summary>
    private static IEnumerable<string> Committed => Corpus.PathsWhere(document => document.Origin != "remote" && !document.Expect.Encrypted);

    [Fact]
    public void Every_jpeg_becomes_a_page_without_re_encoding()
    {
        var (images, wrapped) = (0, 0);

        foreach (var image in Committed.SelectMany(file => EmbeddedImages.Of(file, "DCTDecode")))
        {
            images++;
            wrapped += image.Wrapped ? 1 : 0;

            using var made = ImagePage.Of(image.Bytes, TrueSize);

            Holds(made, image);
        }

        // The 56 of the milestone's table, the three of the variant made of one of its documents by damaging it, the one of
        // the scans parted by blank sheets, the one of the signed invoice, which the invoice it is made of holds too, and the
        // seal of the form decrypted for M11, whose original is encrypted.
        images.Should().Be(62);
        wrapped.Should().Be(5, "a producer's layer over a JPEG, Flate or ASCII85, is taken off first");
    }

    [Theory]
    [InlineData("vendor/opf-format-corpus/imagemagick-false-pdfa1b-jpx.pdf", 2)] // the page's, and its thumbnail
    [InlineData(PrecinctsFile, 1)]
    [InlineData(PlatesFile, 125)]
    public void Every_jpeg_2000_becomes_a_page_without_re_encoding(string file, int count)
    {
        Assert.SkipUnless(Corpus.Paths.Contains(file), $"{file} is a remote document this machine did not fetch");
        var images = 0;

        foreach (var image in EmbeddedImages.Of(file, "JPXDecode"))
        {
            images++;

            using var made = ImagePage.Of(image.Bytes, TrueSize);

            Holds(made, image);
        }

        images.Should().Be(count);
    }

    /// <summary>The image files of the corpus the pages are made of without a rewrite: those of the table's first two rows.</summary>
    public static TheoryData<string> Files() => new(Corpus.Files.Where(file => file.Format is "jpeg" or "jp2").Select(file => file.File));

    [Theory]
    [MemberData(nameof(Files))]
    public void Every_image_file_becomes_a_page_as_the_table_says(string file)
    {
        Assert.SkipUnless(File.Exists(Corpus.PathOf(file)), $"{file} is a remote file this machine did not fetch");
        var expected = Corpus.Files.Single(image => image.File == file).Expect.Image!.Frames.Should().ContainSingle().Which;
        var bytes = Corpus.Read(file);

        using var made = ImagePage.Of(bytes, TrueSize);

        made.Document.Pages.Count.Should().Be(1);
        made.Image.GetRawBytes().Span.SequenceEqual(bytes).Should().BeTrue("the stream is the file byte for byte");
        (made["Width"], made["Height"]).Should().Be((expected.Width.ToString(CultureInfo.InvariantCulture), expected.Height.ToString(CultureInfo.InvariantCulture)));
        made["Filter"].Should().Be(file.EndsWith(".jpg", StringComparison.Ordinal) ? "/DCTDecode" : "/JPXDecode");

        // The size Pillow reads, at the resolution it reads or the fallback, upright: a file it reads none in says so.
        var (across, down) = expected.Resolution is [var x, var y] ? (x, y) : (96, 96);
        var (width, height) = (expected.Width * 72 / across, expected.Height * 72 / down);

        // Its pixels are twice as wide as high, the one thing its density says.
        height = file.EndsWith("no-density.jpg", StringComparison.Ordinal) ? height / 2 : height;
        var turned = expected.Orientation is >= 5 and <= 8;
        made.Page.MediaBox.Width.Should().BeApproximately(turned ? height : width, 0.1);
        made.Page.MediaBox.Height.Should().BeApproximately(turned ? width : height, 0.1);
        made.Codes.Contains(PdfOperationCode.ImageResolutionAssumed).Should().Be(expected.Resolution is null);
        made.Document.Diagnostics.Should().BeEmpty();
    }

    /// <summary>The TIFF files, with the filter and the predictor of their frames' data.</summary>
    public static TheoryData<string, string, string?> TiffFiles() => new()
    {
        { "pillow-drawing-gray-16", "/FlateDecode", "15" },
        { "pillow-drawing-icc", "/FlateDecode", "2" },
        { "pillow-drawing-orientation-6", "/FlateDecode", "2" },
        { "pillow-examiner-guidance-g3-1d", "/CCITTFaxDecode", null },
        { "pillow-examiner-guidance-g3-2d", "/CCITTFaxDecode", null },
        { "pillow-examiner-guidance-g4", "/CCITTFaxDecode", null },
        { "pillow-examiner-guidance-min-is-black", "/CCITTFaxDecode", null },
        { "pillow-examiner-guidance-modified-huffman", "/CCITTFaxDecode", null },
        { "tiffcp-drawing-big-endian", "/LZWDecode", "2" },
        { "tiffcp-drawing-cmyk", "/FlateDecode", "2" },
        { "tiffcp-drawing-deflate-one-strip", "/FlateDecode", null },
        { "tiffcp-drawing-deflate-predictor", "/FlateDecode", "2" },
        { "tiffcp-drawing-jpeg-rgb", "/DCTDecode", null },
        { "tiffcp-drawing-jpeg-ycbcr", "/DCTDecode", null },
        { "tiffcp-drawing-lzw", "/LZWDecode", null },
        { "tiffcp-drawing-lzw-predictor", "/LZWDecode", "2" },
        { "tiffcp-drawing-packbits", "/RunLengthDecode", null },
        { "tiffcp-drawing-palette", "/LZWDecode", null },
        { "tiffcp-drawing-tiles", "/FlateDecode", "2" },
        { "tiffcp-drawing-uncompressed", "/FlateDecode", "15" },
        { "tiffcp-examiner-guidance-g3-fill-bits", "/CCITTFaxDecode", null },
        { "tiffcp-examiner-guidance-g4-fill-order-2", "/CCITTFaxDecode", null },
        { "tiffcp-examiner-guidance-g4-strips", "/CCITTFaxDecode", null },
        { "tiffcp-examiner-guidance-g4-tiles", "/CCITTFaxDecode", null },
        { "tiffcp-examiner-guidance-lzw", "/LZWDecode", null },
        { "tiffcp-examiner-guidance-packbits", "/RunLengthDecode", null },
        { "tiffcp-examiner-guidance-thumbnails", "/CCITTFaxDecode", null },
    };

    [Theory]
    [MemberData(nameof(TiffFiles))]
    public void Every_tiff_frame_becomes_a_page_as_the_table_says(string name, string filter, string? predictor)
    {
        var file = Corpus.Files.Single(image => image.File == $"documents/scan/{name}.tif");
        var frames = file.Expect.Image!.Frames!.Where(frame => frame.Width != 160).ToList();

        using var made = ImagePage.Of(Corpus.Read(file.File), TrueSize);

        made.Document.Pages.Count.Should().Be(frames.Count);
        made.Codes.Contains(PdfOperationCode.ImageFramesSkipped).Should().Be(file.Features.Contains("reduced-resolution-frame"));
        made.Codes.Contains(PdfOperationCode.ImageRewritten).Should().Be(file.Features.Intersect(["jpeg-tables", "uncompressed", "16-bit", "fill-order-2"]).Any());
        made.Codes.Should().NotContain([PdfOperationCode.ImageDataTruncated, PdfOperationCode.ImageResolutionAssumed]);
        made.Document.Diagnostics.Should().BeEmpty();

        for (var number = 0; number < frames.Count; number++)
        {
            var (frame, page) = (frames[number], made.Document.Pages[(PdfPageIndex)number]);
            var turned = frame.Orientation is >= 5 and <= 8;
            var (across, down) = (frame.Width * 72 / frame.Resolution![0], frame.Height * 72 / frame.Resolution[1]);
            page.MediaBox.Width.Should().BeApproximately(turned ? down : across, 0.1);
            page.MediaBox.Height.Should().BeApproximately(turned ? across : down, 0.1);

            var parts = page.Resources.GetDictionary(PdfName.XObject)!.Select(entry => (PdfStream)entry.Value.Resolve()!).ToList();
            parts.Should().HaveCountGreaterThanOrEqualTo(1).And.OnlyContain(part => ImagePage.Written(part.Dictionary.Get(PdfName.Filter)) == filter);
            parts.Select(part => ImagePage.Written(part.Dictionary.GetDictionary(PdfName.Get("DecodeParms"))?.GetRaw(PdfName.Get("Predictor")))).Should().OnlyContain(value => value == predictor);
        }
    }

    [Theory]
    [InlineData("tiffcp-drawing-bigtiff")]
    [InlineData("tiffcp-drawing-separate-planes")]
    public void A_tiff_file_the_table_refuses_is_refused(string name)
    {
        var make = () => ImagePage.Of(Corpus.Read($"documents/scan/{name}.tif"));

        make.Should().Throw<PdfImageException>().Which.Fault.Should().Be(PdfImageFault.Unsupported);
    }

    [Fact]
    public void Every_ccitt_strip_becomes_a_page_without_re_encoding()
    {
        var groups = new Dictionary<int, int>();

        foreach (var fax in Committed.SelectMany(EmbeddedImages.Faxes))
        {
            groups[fax.Group] = groups.GetValueOrDefault(fax.Group) + 1;

            using var made = ImagePage.Of(fax.Tiff, TrueSize);

            made.Document.Pages.Count.Should().Be(1, fax.Name);
            made.Image.GetRawBytes().Span.SequenceEqual(fax.Bytes).Should().BeTrue($"{fax.Name}: the stream is the strip byte for byte");
            made.Document.Diagnostics.Should().BeEmpty(fax.Name);
        }

        // The 70 of the milestone's table, the 46 of the variants made of two of its documents by damaging them, and the
        // five of the scans parted by blank sheets.
        groups.Should().BeEquivalentTo(new Dictionary<int, int> { [4] = 120, [3] = 1 });
    }

    [Fact]
    public void Image_pages_are_deterministic()
    {
        var files = Committed.SelectMany(file => (EmbeddedImage[])[.. EmbeddedImages.Of(file, "DCTDecode"), .. EmbeddedImages.Of(file, "JPXDecode")]).Select(image => image.Bytes).ToList();
        var parts = files.Select(bytes => PdfAssemblyPart.FromImage(() => new MemoryStream(bytes))).ToList();

        using var one = ImagePage.Of(parts);
        using var other = ImagePage.Of(parts);

        one.Document.Pages.Count.Should().Be(files.Count);
        other.Bytes.Should().Equal(one.Bytes);
    }

    [Fact]
    public void Every_png_file_becomes_a_page_as_the_table_says()
    {
        var files = Corpus.Files.Where(file => file.Format == "png").ToList();
        var (kept, rewritten) = (0, 0);

        foreach (var file in files)
        {
            var bytes = File.ReadAllBytes(Corpus.PathOf(file.File));
            var part = PdfAssemblyPart.FromImage(() => new MemoryStream(bytes), TrueSize);

            if (file.Expect.Image!.Frames is not [var frame])
            {
                FluentActions.Invoking(() => new PdfAssembler().Analyze([part])).Should().Throw<PdfImageException>(file.File);
                continue;
            }

            using var made = ImagePage.Of([part]);

            // The type of the colors and the interlacing lie at the same place of every file.
            var again = bytes[25] is 4 or 6 || bytes[28] == 1 || file.File.EndsWith("/tm3n3p02.png", StringComparison.Ordinal);
            made["Width"].Should().Be(frame.Width.ToString(CultureInfo.InvariantCulture), file.File);
            made["Height"].Should().Be(frame.Height.ToString(CultureInfo.InvariantCulture), file.File);
            made["Filter"].Should().Be("/FlateDecode", file.File);
            made.Codes.Contains(PdfOperationCode.ImageRewritten).Should().Be(again, file.File);
            made.Codes.Should().NotContain(PdfOperationCode.ImageDataTruncated, file.File);
            made.Codes.Contains(PdfOperationCode.ImageFramesSkipped).Should().Be(file.Features.Contains("animated-png"), file.File);
            made.Document.Diagnostics.Should().BeEmpty(file.File);
            (kept, rewritten) = again ? (kept, rewritten + 1) : (kept + 1, rewritten);

            if (frame.Resolution is [var across, var down])
            {
                var (width, height) = frame.Orientation >= 5 ? (frame.Height / down, frame.Width / across) : (frame.Width / across, frame.Height / down);
                made.Page.MediaBox.Width.Should().BeApproximately(width * 72, 0.01, file.File);
                made.Page.MediaBox.Height.Should().BeApproximately(height * 72, 0.01, file.File);
            }
        }

        (kept, rewritten, files.Count).Should().Be((112, 47, 172));
    }

    [Fact]
    public void An_interlaced_png_shows_the_samples_of_its_twin_that_is_not()
    {
        var twins = Corpus.Files.Select(file => file.File).Where(file => file.StartsWith("vendor/pngsuite/basi", StringComparison.Ordinal)).ToList();

        foreach (var file in twins)
        {
            using var interlaced = ImagePage.Of(File.ReadAllBytes(Corpus.PathOf(file)));
            using var plain = ImagePage.Of(File.ReadAllBytes(Corpus.PathOf(file.Replace("/basi", "/basn", StringComparison.Ordinal))));

            interlaced.Image.Decode().ToArray().Should().Equal(plain.Image.Decode().ToArray(), file);
        }

        twins.Should().HaveCount(15);
    }

    [Fact]
    public void Pages_of_png_files_are_deterministic()
    {
        var parts = Corpus.Files.Where(file => file.Format == "png" && file.Expect.Image!.Frames is not null)
            .Select(file => PdfAssemblyPart.FromImage(Corpus.PathOf(file.File))).ToList();

        using var one = ImagePage.Of(parts);
        using var other = ImagePage.Of(parts);

        one.Document.Pages.Count.Should().Be(parts.Count);
        other.Bytes.Should().Equal(one.Bytes);
    }

    [Fact]
    public void Pages_of_tiff_files_are_deterministic()
    {
        var files = TiffFiles().Select(row => Corpus.Files.Single(image => image.File == $"documents/scan/{row.Data.Item1}.tif")).ToList();
        var parts = files.Select(file => PdfAssemblyPart.FromImage(Corpus.PathOf(file.File))).ToList();

        using var one = ImagePage.Of(parts);
        using var other = ImagePage.Of(parts);

        // The frames 160 pixels wide are the smaller copies, which are no pages.
        one.Document.Pages.Count.Should().Be(files.Sum(file => file.Expect.Image!.Frames!.Count(frame => frame.Width != 160)));
        other.Bytes.Should().Equal(one.Bytes);
    }

    private static void Holds(ImagePage made, EmbeddedImage image)
    {
        made.Document.Pages.Count.Should().Be(1, image.Name);
        made.Image.GetRawBytes().Span.SequenceEqual(image.Bytes).Should().BeTrue($"{image.Name}: the stream is the file byte for byte");
        made["Width"].Should().Be(image.Width?.ToString(CultureInfo.InvariantCulture), image.Name);

        if (!image.Name.StartsWith(AlteredHeight, StringComparison.Ordinal))
        {
            made["Height"].Should().Be(image.Height?.ToString(CultureInfo.InvariantCulture), image.Name);
        }

        made.Document.Diagnostics.Should().BeEmpty(image.Name);
    }

    /// <summary>
    /// The memory a volume of images takes: what their headers hold, not their data. A nested class, so that it runs alone in
    /// the <see cref="TimingCollection"/>: it measures the heap of the whole process.
    /// </summary>
    [Collection(TimingCollection.Name)]
    public sealed class Budgets
    {
        /// <summary>The most the retained heap may stand above what it was before the write, at any checkpoint.</summary>
        private const long Ceiling = 4 * 1024 * 1024;

        private static readonly int[] Tenths = [10, 20, 30, 40, 50, 60, 70, 80, 90, 100];

        [Fact]
        public void A_volume_of_images_holds_their_headers_and_not_their_data()
        {
            // Forty images of 8 MB each: 320 MB written under a few.
            var parts = Enumerable.Range(1, 40)
                .Select(i => PdfAssemblyPart.FromImage(() => new SparseStream(ImageFiles.Jpeg(4000 + i, 3000, 3)[..^2], 8 * 1024 * 1024)))
                .ToList();

            Holds(parts, 320L * 1024 * 1024);
        }

        [Fact]
        public void The_volume_of_125_plates_holds_their_headers_and_not_their_data()
        {
            Assert.SkipUnless(Corpus.Paths.Contains(PlatesFile), $"{PlatesFile} is a remote document this machine did not fetch");
            var directory = Directory.CreateTempSubdirectory("adcodicem-plates-");

            try
            {
                var parts = new List<PdfAssemblyPart>();
                var length = 0L;

                foreach (var image in EmbeddedImages.Of(PlatesFile, "JPXDecode"))
                {
                    var path = Path.Combine(directory.FullName, $"{image.Name}.jp2");
                    File.WriteAllBytes(path, image.Bytes);
                    length += image.Bytes.Length;
                    parts.Add(PdfAssemblyPart.FromImage(path));
                }

                parts.Should().HaveCount(125);
                Holds(parts, length);
            }
            finally
            {
                directory.Delete(recursive: true);
            }
        }

        [Fact]
        public void An_interlaced_image_made_again_holds_rows_of_it_and_not_its_samples()
        {
            // 6,000 by 5,000 pixels of three bytes and an opacity: 120 MB of samples, all of them zero.
            const int Width = 6000, Height = 5000;
            using var data = new MemoryStream();

            using (var zlib = new ZLibStream(data, CompressionLevel.Fastest, leaveOpen: true))
            {
                // The passes' rows take a byte each beside their pixels: fewer than two rows' for one of the image.
                zlib.Write(new byte[(Width * Height * 4) + (Height * 2)]);
            }

            var file = PngFiles.Of(PngFiles.Header(Width, Height, 8, 6, interlace: 1), PngFiles.Chunk("IDAT", data.ToArray()));
            var assembler = new PdfAssembler();
            var plan = assembler.Analyze([PdfAssemblyPart.FromImage(() => new MemoryStream(file))]);
            using var output = new CheckpointStream(long.MaxValue, []);
            var before = GC.GetTotalAllocatedBytes(precise: true);

            _ = assembler.Write(plan, output);

            (GC.GetTotalAllocatedBytes(precise: true) - before).Should().BeLessThan(8 * 1024 * 1024);
        }

        private static void Holds(List<PdfAssemblyPart> parts, long length)
        {
            var token = TestContext.Current.CancellationToken;
            var assembler = new PdfAssembler();
            var plan = assembler.Analyze(parts, cancellationToken: token);
            var counting = new CheckpointStream(long.MaxValue, []);
            _ = assembler.Write(plan, counting, cancellationToken: token);
            counting.Length.Should().BeGreaterThan(length);
            var before = CheckpointStream.Retained();
            var output = new CheckpointStream(counting.Length, Tenths);

            _ = assembler.Write(plan, output, cancellationToken: token);

            output.Checkpoints.Should().HaveCount(Tenths.Length);
            output.Checkpoints.Max().Should().BeLessThan(before + Ceiling, $"{parts.Count} images are {length:N0} B, and {before:N0} B were held before the write");
        }
    }
}
