using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Images;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>#1120: what the page of a PNG file takes from its chunks, which images are encoded otherwise, and which files are refused.</summary>
public class PngPageTests
{
    private static readonly PdfImagePageOptions Untouched = new() { AllowLosslessRewrites = false };

    /// <summary>A palette of 256 colors.</summary>
    private static readonly byte[] Palette = [.. Enumerable.Range(0, 768).Select(i => (byte)(i * 7))];

    public static TheoryData<int, int> Kinds => new()
    {
        { 0, 1 }, { 0, 2 }, { 0, 4 }, { 0, 8 }, { 0, 16 }, { 2, 8 }, { 2, 16 }, { 3, 1 }, { 3, 2 }, { 3, 4 }, { 3, 8 }, { 4, 8 }, { 4, 16 }, { 6, 8 }, { 6, 16 },
    };

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Every_color_type_and_depth_keeps_its_samples(int type, int bits)
    {
        var samples = PngFiles.Samples(13, 11, bits, type);
        using var made = ImagePage.Of(File(13, 11, bits, type, samples));

        Holds(made, 13, 11, bits, type, samples);
        made.Document.Version.Should().Be(bits == 16 ? PdfVersion.Pdf15 : PdfVersion.Pdf14);
        made.Codes.Should().Equal(type is 4 or 6 ? [PdfOperationCode.ImageRewritten, PdfOperationCode.ImageResolutionAssumed] : [PdfOperationCode.ImageResolutionAssumed]);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void An_interlaced_image_has_its_rows_put_together(int type, int bits)
    {
        foreach (var (width, height) in (ReadOnlySpan<(int, int)>)[(13, 11), (1, 1), (4, 9), (5, 1), (1, 5), (2, 2), (8, 8), (33, 17)])
        {
            var samples = PngFiles.Samples(width, height, bits, type);
            using var made = ImagePage.Of(File(width, height, bits, type, samples, interlaced: true));

            Holds(made, width, height, bits, type, samples);
            made.Report.Entries[0].Code.Should().Be(PdfOperationCode.ImageRewritten);
            made.Report.Entries[0].Message.Should().Contain("is interlaced");
            made.Codes.Should().NotContain(PdfOperationCode.ImageDataTruncated);
        }
    }

    [Theory]
    [InlineData(0, 8, true, 1)]
    [InlineData(2, 16, true, 3)]
    [InlineData(6, 8, false, 3)]
    public void Samples_made_again_are_predicted_and_compressed(int type, int bits, bool interlaced, int colors)
    {
        using var made = ImagePage.Of(File(13, 11, bits, type, PngFiles.Samples(13, 11, bits, type), interlaced));

        made["Filter"].Should().Be("/FlateDecode");
        made["DecodeParms"].Should().Be($"<</Predictor 15 /Colors {colors} /BitsPerComponent {bits} /Columns 13>>");
    }

    [Theory]
    [InlineData(0, 4)]
    [InlineData(3, 8)]
    public void Samples_no_neighbor_predicts_are_compressed_alone(int type, int bits)
    {
        using var made = ImagePage.Of(File(13, 11, bits, type, PngFiles.Samples(13, 11, bits, type), interlaced: true));

        made["Filter"].Should().Be("/FlateDecode");
        made["DecodeParms"].Should().BeNull();
    }

    [Fact]
    public void An_image_a_stream_holds_as_it_is_keeps_its_data_byte_for_byte()
    {
        var data = PngFiles.Compressed(PngFiles.Filtered(13, 11, 8, 2, PngFiles.Samples(13, 11, 8, 2)));
        var file = PngFiles.Of(PngFiles.Header(13, 11, 8, 2), PngFiles.Chunk("IDAT", data[..7]), PngFiles.Chunk("IDAT", []), PngFiles.Chunk("IDAT", data[7..]));

        using var made = ImagePage.Of(file, Untouched);

        made.Image.GetRawBytes().ToArray().Should().Equal(data);
        made["DecodeParms"].Should().Be("<</Predictor 15 /Colors 3 /BitsPerComponent 8 /Columns 13>>");
        made["ColorSpace"].Should().Be("/DeviceRGB");
        made["Mask"].Should().BeNull();
        made["SMask"].Should().BeNull();
        made.Codes.Should().Equal(PdfOperationCode.ImageResolutionAssumed);
    }

    [Theory]
    [InlineData(0, 1, new byte[] { 0, 1 }, "[1 1]")]
    [InlineData(0, 4, new byte[] { 0xFF, 0xF7 }, "[7 7]")] // the high bits are none of a sample's
    [InlineData(0, 16, new byte[] { 0x12, 0x34 }, "[4660 4660]")]
    [InlineData(2, 8, new byte[] { 0, 1, 0, 2, 0, 255 }, "[1 1 2 2 255 255]")]
    [InlineData(2, 16, new byte[] { 0xFF, 0xFF, 0, 0, 0, 1 }, "[65535 65535 0 0 1 1]")]
    public void The_one_transparent_color_is_a_color_key(int type, int bits, byte[] transparency, string mask)
    {
        using var made = ImagePage.Of(File(13, 11, bits, type, PngFiles.Samples(13, 11, bits, type), false, PngFiles.Chunk("tRNS", transparency)), Untouched);

        made["Mask"].Should().Be(mask);
        made["SMask"].Should().BeNull();
    }

    [Theory]
    [InlineData(new byte[] { 0 }, "[0 0]")]
    [InlineData(new byte[] { 255, 255, 0 }, "[2 2]")]
    [InlineData(new byte[] { 255, 0, 0, 0, 255 }, "[1 3]")]
    [InlineData(new byte[] { 255, 255 }, null)]
    [InlineData(new byte[] { }, null)]
    public void Transparent_colors_of_a_palette_that_follow_one_another_are_a_color_key(byte[] opacities, string? mask)
    {
        using var made = ImagePage.Of(File(13, 11, 4, 3, PngFiles.Samples(13, 11, 4, 3), false, PngFiles.Chunk("tRNS", opacities)), Untouched);

        made["Mask"].Should().Be(mask);
        made["SMask"].Should().BeNull();
        made.Document.Version.Should().Be(PdfVersion.Pdf14);
    }

    [Theory]
    [InlineData(new byte[] { 0, 255, 0 }, false)]
    [InlineData(new byte[] { 128 }, false)]
    [InlineData(new byte[] { 128, 0 }, false)]
    [InlineData(new byte[] { 0, 128 }, false)]
    [InlineData(new byte[] { 255, 1, 2, 3 }, true)]
    public void A_partly_transparent_palette_keeps_its_samples_and_gains_a_soft_mask(byte[] opacities, bool interlaced)
    {
        var samples = PngFiles.Samples(13, 11, 4, 3);
        var file = File(13, 11, 4, 3, samples, interlaced, PngFiles.Chunk("tRNS", opacities));

        using var made = ImagePage.Of(file);

        made.Image.Decode().ToArray().Should().Equal(samples);
        made["Mask"].Should().BeNull();
        var mask = made.Image.Dictionary.GetStream(PdfName.Get("SMask"))!;
        mask.Dictionary.GetInteger(PdfName.Get("BitsPerComponent")).Should().Be(8);
        mask.Decode().ToArray().Should().Equal(
            Enumerable.Range(0, 13 * 11).Select(i => PngFiles.Get(samples.AsSpan(i / 13 * 7, 7), i % 13, 4)).Select(index => index < opacities.Length ? opacities[index] : (byte)255));
        made.Report.Entries[0].Code.Should().Be(PdfOperationCode.ImageRewritten);
        Refused(file, PdfImageFault.RewriteRefused, nameof(PdfImagePageOptions.AllowLosslessRewrites), Untouched);
    }

    [Theory]
    [InlineData(0, new byte[] { 1 })]
    [InlineData(2, new byte[] { 0, 1 })]
    [InlineData(4, new byte[] { 0, 1 })]
    public void Transparency_of_another_length_or_beside_an_opacity_is_not_read(int type, byte[] transparency)
    {
        using var made = ImagePage.Of(File(13, 11, 8, type, PngFiles.Samples(13, 11, 8, type), false, PngFiles.Chunk("tRNS", transparency)));

        made["Mask"].Should().BeNull();
    }

    [Theory]
    [InlineData(0, true, "interlaced")]
    [InlineData(4, false, "opacity")]
    [InlineData(6, false, "opacity")]
    public void An_image_that_must_be_encoded_otherwise_is_refused_where_the_caller_wants_none(int type, bool interlaced, string named)
    {
        var file = File(13, 11, 8, type, PngFiles.Samples(13, 11, 8, type), interlaced);

        Refused(file, PdfImageFault.RewriteRefused, named, Untouched);
        Refused(file, PdfImageFault.RewriteRefused, nameof(PdfImagePageOptions.AllowLosslessRewrites), Untouched);
    }

    [Fact]
    public void A_palette_holds_the_colors_its_samples_can_name()
    {
        using var made = ImagePage.Of(File(13, 11, 2, 3, PngFiles.Samples(13, 11, 2, 3)));

        made["ColorSpace"].Should().Be($"[/Indexed /DeviceRGB 3 <{Convert.ToHexString(Palette.AsSpan(0, 12))}>]");
    }

    [Fact]
    public void A_profile_is_carried_as_the_file_compresses_it()
    {
        var profile = ImageFiles.Icc("RGB");
        var file = File(13, 11, 8, 3, PngFiles.Samples(13, 11, 8, 3), false, PngFiles.Profile(profile));

        using var made = ImagePage.Of(file);

        var indexed = made.Image.Dictionary.GetArray(PdfName.Get("ColorSpace"))!;
        var based = (PdfArray)indexed[1].Resolve()!;
        var stream = (PdfStream)based[1].Resolve()!;
        stream.GetRawBytes().ToArray().Should().Equal(PngFiles.Compressed(profile));
        stream.Decode().ToArray().Should().Equal(profile);
        ImagePage.Written(stream.Dictionary.GetRaw(PdfName.Get("Alternate"))).Should().Be("/DeviceRGB");
        made.Codes.Should().Equal(PdfOperationCode.ImageResolutionAssumed);
    }

    [Theory]
    [MemberData(nameof(BadProfiles))]
    public void A_profile_that_cannot_be_used_is_left_out_and_reported(string what, byte[] chunk)
    {
        using var made = ImagePage.Of(File(13, 11, 8, 2, PngFiles.Samples(13, 11, 8, 2), false, PngFiles.Chunk("iCCP", chunk)));

        made["ColorSpace"].Should().Be("/DeviceRGB", what);
        made.Codes.Should().Contain(PdfOperationCode.ImageColorProfileIgnored, what);
    }

    public static TheoryData<string, byte[]> BadProfiles()
    {
        var profile = ImageFiles.Icc("RGB");
        var compressed = PngFiles.Compressed(profile);

        return new()
        {
            { "gray", [65, 0, 0, .. PngFiles.Compressed(ImageFiles.Icc("GRAY"))] },
            { "cut short of its length", [65, 0, 0, .. PngFiles.Compressed(profile[..^1])] },
            { "cut within its header", [65, 0, 0, .. PngFiles.Compressed(profile[..100])] },
            { "not compressed", [65, 0, 0, .. profile] },
            { "compressed data cut", [65, 0, 0, .. compressed[..20]] },
            { "another compression", [65, 0, 1, .. compressed] },
            { "no name's end", [.. Enumerable.Repeat((byte)65, 100)] },
            { "a name alone", [65, 0] },
            { "nothing", [] },
        };
    }

    [Fact]
    public void A_profile_as_long_as_the_guard_lets_it_be_is_carried()
    {
        var part = PdfAssemblyPart.FromImage(() => new MemoryStream(File(13, 11, 8, 2, PngFiles.Samples(13, 11, 8, 2), false, PngFiles.Profile(ImageFiles.Icc("RGB", length: 5000)))));

        using var made = ImagePage.Of([part], Bounded(5000));

        made.Codes.Should().NotContain(PdfOperationCode.ImageColorProfileIgnored);
        FluentActions.Invoking(() => ImagePage.Of([part], Bounded(4999))).Should().Throw<PdfLimitExceededException>();
    }

    [Fact]
    public void A_profile_is_not_read_past_the_length_it_states()
    {
        // A stored block of all of it, which ends where the inflater's read of the file does; nine bytes that end the data follow.
        var profile = ImageFiles.Icc("RGB", length: 8187);
        byte[] compressed = [0x78, 0x01, 0, 0xFB, 0x1F, 0x04, 0xE0, .. profile, 1, 0, 0, 0xFF, 0xFF, 0, 0, 0, 0];
        var file = File(13, 11, 8, 2, PngFiles.Samples(13, 11, 8, 2), false, PngFiles.Chunk("iCCP", [65, 0, 0, .. compressed]));
        var tail = file.AsSpan().IndexOf(compressed) + compressed.Length - 9;
        var stream = new StartsStream(file);

        _ = new PdfAssembler().Analyze([PdfAssemblyPart.FromImage(() => stream)]);

        stream.Starts.Should().Contain(tail - 8192, "the profile is read").And.NotContain(tail);
    }

    [Fact]
    public void An_analysis_canceled_while_it_reads_a_profile_stops()
    {
        using var canceled = new CancellationTokenSource();
        var profile = ImageFiles.Icc("RGB", length: 4_000_000);
        new Random(1).NextBytes(profile.AsSpan(128));
        var file = File(13, 11, 8, 2, PngFiles.Samples(13, 11, 8, 2), false, PngFiles.Profile(profile));
        var stream = new CancelingStream(file, canceled);

        FluentActions.Invoking(() => new PdfAssembler().Analyze([PdfAssemblyPart.FromImage(() => stream)], cancellationToken: canceled.Token)).Should().Throw<OperationCanceledException>();
        stream.Total.Should().BeLessThan(file.Length / 2);
    }

    [Fact]
    public void A_profile_is_not_read_past_what_a_stream_may_decode_to()
    {
        // A header that says a gigabyte follows, over data that inflates to more than the guard: refused without reading it all.
        var profile = ImageFiles.Icc("RGB", length: 300_000);
        profile[0] = 0x40;
        var file = File(13, 11, 8, 2, PngFiles.Samples(13, 11, 8, 2), false, PngFiles.Profile(profile));

        var refused = () => ImagePage.Of([PdfAssemblyPart.FromImage(() => new MemoryStream(file))], Bounded(100_000));

        refused.Should().Throw<PdfLimitExceededException>().WithMessage("*ICC profile*MaxDecodedStreamLength*").Which.Code.Should().Be(PdfDiagnosticCode.LimitDecodedStream);
    }

    [Fact]
    public void Samples_made_again_are_held_to_what_a_stream_may_decode_to()
    {
        // 143 rows' bytes and one a row that names its filter.
        var file = File(13, 11, 8, 0, PngFiles.Samples(13, 11, 8, 0), interlaced: true);
        var decoded = PngFiles.Filtered(13, 11, 8, 0, new byte[143], interlaced: true).Length;
        var part = PdfAssemblyPart.FromImage(() => new MemoryStream(file));

        using var made = ImagePage.Of([part], Bounded(decoded));
        var refused = () => ImagePage.Of([part], Bounded(decoded - 1));

        made.Codes.Should().NotContain(PdfOperationCode.ImageDataTruncated);
        refused.Should().Throw<PdfLimitExceededException>().WithMessage("*PNG image*MaxDecodedStreamLength*").Which.Code.Should().Be(PdfDiagnosticCode.LimitDecodedStream);
    }

    [Fact]
    public void An_opacity_made_of_a_palettes_indexes_is_held_to_the_same_bound()
    {
        // One bit a pixel in the file, a byte in the mask.
        var file = File(800, 10, 1, 3, PngFiles.Samples(800, 10, 1, 3), false, PngFiles.Chunk("tRNS", [128]));

        var refused = () => ImagePage.Of([PdfAssemblyPart.FromImage(() => new MemoryStream(file))], Bounded(7_999));
        using var made = ImagePage.Of([PdfAssemblyPart.FromImage(() => new MemoryStream(file))], Bounded(8_000));

        refused.Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCode.LimitDecodedStream);
    }

    [Fact]
    public void Samples_the_files_data_could_not_decode_to_are_refused_before_any_is_made()
    {
        // Ten bytes decode to 10,320 at most, and 64 MB are always made: rows of an opacity and a gray, and the byte that names their filter.
        byte[] Sized(uint width, uint height) => PngFiles.Of(PngFiles.Header(width, height, 8, 4), PngFiles.Chunk("IDAT", PngFiles.Compressed([0, 1, 2])[..10]));

        Refused(Sized(100_000_000, 1), PdfImageFault.Damaged, "too short for 100000000 by 1 pixels");
        Refused(Sized(1, 80_000_000), PdfImageFault.Damaged, "too short");
        Refused(Sized(524_288, 64), PdfImageFault.Damaged, "too short");
        using var made = ImagePage.Of(Sized(524_287, 64));
        made.Codes.Should().Contain(PdfOperationCode.ImageDataTruncated);
    }

    [Fact]
    public void Sizes_past_any_count_are_refused_by_the_guard()
    {
        var file = PngFiles.Of(PngFiles.Header(int.MaxValue, int.MaxValue, 16, 6, interlace: 1), PngFiles.Chunk("IDAT", PngFiles.Compressed([0, 1, 2])));

        FluentActions.Invoking(() => ImagePage.Of(file)).Should().Throw<PdfLimitExceededException>().WithMessage("*MaxDecodedStreamLength*");
        FluentActions.Invoking(() => ImagePage.Of([PdfAssemblyPart.FromImage(() => new MemoryStream(file))], new() { ReaderOptions = new() { Limits = PdfReaderLimits.Unbounded } }))
            .Should().Throw<PdfLimitExceededException>("the samples pass what one stream holds, however it is read");
    }

    [Theory]
    [InlineData(2835, 2835, 1, 72.009)]
    [InlineData(11811, 11811, 1, 299.9994)]
    public void The_resolution_in_meters_gives_the_pages_size(uint x, uint y, int unit, double dpi)
    {
        using var made = ImagePage.Of(File(120, 80, 8, 0, PngFiles.Samples(120, 80, 8, 0), false, PngFiles.PhysicalSize(x, y, unit)));

        made.Page.MediaBox.Width.Should().BeApproximately(120 * 72 / dpi, 0.01);
        made.Codes.Should().BeEmpty();
    }

    [Fact]
    public void Pixels_of_a_shape_alone_are_drawn_in_it()
    {
        // Twice as many columns as rows a unit: a pixel is half as wide as it is high.
        using var made = ImagePage.Of(File(120, 80, 8, 0, PngFiles.Samples(120, 80, 8, 0), false, PngFiles.PhysicalSize(2, 1, 0)));
        using var unknown = ImagePage.Of(File(120, 80, 8, 0, PngFiles.Samples(120, 80, 8, 0), false, PngFiles.PhysicalSize(0, 1, 0)));

        (made.Page.MediaBox.Width / made.Page.MediaBox.Height).Should().BeApproximately(0.75, 0.001);
        (unknown.Page.MediaBox.Width / unknown.Page.MediaBox.Height).Should().BeApproximately(1.5, 0.001);
        made.Codes.Should().Equal(PdfOperationCode.ImageResolutionAssumed);
    }

    [Theory]
    [InlineData(2, false, 3)]
    [InlineData(6, true, 3)]
    [InlineData(2, false, 4)]
    public void The_exif_chunk_gives_the_orientation_and_a_resolution_the_file_does_not(int type, bool interlaced, int whole)
    {
        var exif = PngFiles.Chunk("eXIf", ImageFiles.Exif(6, (72, 1), (72, 1), 2, whole: whole)[10..]);
        var second = PngFiles.Chunk("eXIf", ImageFiles.Exif(3)[10..]);

        using var made = ImagePage.Of(File(120, 80, 8, type, PngFiles.Samples(120, 80, 8, type), interlaced, exif, second));

        (made.Page.MediaBox.Width, made.Page.MediaBox.Height).Should().Be((80, 120));
        made.Codes.Should().Contain(PdfOperationCode.ImageMetadataStripped).And.NotContain(PdfOperationCode.ImageResolutionAssumed);
    }

    [Fact]
    public void What_the_data_of_a_palettes_indexes_beyond_the_first_says_is_not_read_twice()
    {
        // A second palette, a second transparency, and one after the data: the first of each stands.
        var samples = PngFiles.Samples(13, 11, 1, 3);
        byte[] first = [1, 2, 3, 4, 5, 6];
        var data = PngFiles.Compressed(PngFiles.Filtered(13, 11, 1, 3, samples));

        using var made = ImagePage.Of(PngFiles.Of(
            PngFiles.Header(13, 11, 1, 3),
            PngFiles.Chunk("PLTE", first),
            PngFiles.Chunk("PLTE", [9, 9, 9, 9, 9, 9]),
            PngFiles.Chunk("tRNS", [255, 0, 7]),
            PngFiles.Chunk("tRNS", [0, 0]),
            PngFiles.Chunk("IDAT", data)));
        using var late = ImagePage.Of(PngFiles.Of(PngFiles.Header(13, 11, 1, 3), PngFiles.Chunk("PLTE", first), PngFiles.Chunk("IDAT", data), PngFiles.Chunk("tRNS", [255, 0])));

        made["ColorSpace"].Should().Be("[/Indexed /DeviceRGB 1 <010203040506>]");
        made["Mask"].Should().Be("[1 1]", "an opacity past the palette's colors says nothing");
        late["Mask"].Should().BeNull();
    }

    [Theory]
    [InlineData(2835, 120, 80)]
    [InlineData(1, 60, 40)]
    public void The_resolution_of_the_file_comes_before_the_exif_chunks_where_it_is_plausible(uint perMeter, double width, double height)
    {
        using var made = ImagePage.Of(File(120, 80, 8, 2, PngFiles.Samples(120, 80, 8, 2), false, PngFiles.PhysicalSize(perMeter, perMeter, 1), PngFiles.Chunk("eXIf", ImageFiles.Exif(1, (144, 1), (144, 1), 2)[10..])));

        made.Page.MediaBox.Width.Should().BeApproximately(width, 0.02);
        made.Page.MediaBox.Height.Should().BeApproximately(height, 0.02);
    }

    [Fact]
    public void An_exif_chunk_is_read_no_further_than_a_jpeg_files_segment_goes()
    {
        // Its first directory, which says the image is turned, lies at 70,000 bytes, then at 1,000.
        using var past = ImagePage.Of(File(120, 80, 8, 2, PngFiles.Samples(120, 80, 8, 2), chunks: PngFiles.Chunk("eXIf", Turned(70_000))));
        using var within = ImagePage.Of(File(120, 80, 8, 2, PngFiles.Samples(120, 80, 8, 2), chunks: PngFiles.Chunk("eXIf", Turned(1_000))));

        past.Page.MediaBox.Width.Should().BeGreaterThan(past.Page.MediaBox.Height);
        within.Page.MediaBox.Width.Should().BeLessThan(within.Page.MediaBox.Height);

        static byte[] Turned(int at) =>
            [.. "II*\0"u8, .. BitConverter.GetBytes(at), .. new byte[at - 8], 1, 0, 0x12, 1, 3, 0, 1, 0, 0, 0, 6, 0, 0, 0, 0, 0, 0, 0];
    }

    [Fact]
    public void An_exif_chunk_that_starts_as_a_jpeg_files_does_is_read()
    {
        using var made = ImagePage.Of(File(120, 80, 8, 2, PngFiles.Samples(120, 80, 8, 2), chunks: PngFiles.Chunk("eXIf", ImageFiles.Exif(6, (72, 1), (72, 1), 2)[4..])));

        (made.Page.MediaBox.Width, made.Page.MediaBox.Height).Should().Be((80, 120));
    }

    [Theory]
    [InlineData(PdfImageMetadataPolicy.Keep)]
    [InlineData(PdfImageMetadataPolicy.Strip)]
    public void Metadata_is_left_out_whatever_the_policy_and_counted(PdfImageMetadataPolicy policy)
    {
        byte[] file =
        [
            .. File(13, 11, 8, 0, PngFiles.Samples(13, 11, 8, 0), false,
                PngFiles.Chunk("tEXt", new byte[10]), PngFiles.Chunk("zTXt", new byte[20]), PngFiles.Chunk("iTXt", new byte[30]), PngFiles.Chunk("tIME", new byte[7]), PngFiles.Chunk("eXIf", new byte[40])),
            1, 2, 3,
        ];

        using var made = ImagePage.Of(file, new() { Metadata = policy });

        var entry = made.Report.Entries.Single(entry => entry.Code == PdfOperationCode.ImageMetadataStripped);
        entry.Message.Should().Contain("170 bytes");
        made.Bytes.AsSpan().IndexOf("tEXt"u8).Should().Be(-1);
    }

    [Theory]
    [InlineData(new[] { "gAMA" }, true)]
    [InlineData(new[] { "cHRM" }, true)]
    [InlineData(new[] { "cICP" }, true)]
    [InlineData(new[] { "sRGB", "cICP" }, true)]
    [InlineData(new[] { "sRGB", "gAMA", "cHRM" }, false)]
    [InlineData(new[] { "gAMA", "sRGB" }, false)]
    [InlineData(new[] { "sBIT", "bKGD", "hIST", "sPLT" }, false)]
    public void A_gamma_or_chromaticities_are_reported_where_nothing_stands_in_their_place(string[] chunks, bool reported)
    {
        using var made = ImagePage.Of(File(13, 11, 8, 2, PngFiles.Samples(13, 11, 8, 2), false, [.. chunks.Select(type => PngFiles.Chunk(type, new byte[4]))]));
        using var profiled = ImagePage.Of(File(13, 11, 8, 2, PngFiles.Samples(13, 11, 8, 2), false, [PngFiles.Profile(ImageFiles.Icc("RGB")), .. chunks.Select(type => PngFiles.Chunk(type, new byte[4]))]));

        made.Codes.Contains(PdfOperationCode.ImageCalibrationIgnored).Should().Be(reported);
        profiled.Codes.Contains(PdfOperationCode.ImageCalibrationIgnored).Should().Be(chunks.Contains("cICP"));
    }

    [Fact]
    public void An_animated_file_gives_its_default_image_and_says_so()
    {
        var samples = PngFiles.Samples(13, 11, 8, 0);
        using var made = ImagePage.Of(File(13, 11, 8, 0, samples, false, PngFiles.Chunk("acTL", new byte[8]), PngFiles.Chunk("fcTL", new byte[26])));

        made.Image.Decode().ToArray().Should().Equal(samples);
        made.Codes.Should().Equal(PdfOperationCode.ImageFramesSkipped, PdfOperationCode.ImageResolutionAssumed);
        made.Document.Pages.Count.Should().Be(1);
    }

    [Theory]
    [InlineData(4, 1, 8)]
    [InlineData(2, 1, 0)]
    [InlineData(0, 2, 0)]
    [InlineData(5, 8, 0)]
    [InlineData(1, 8, 0)]
    [InlineData(3, 16, 0)]
    [InlineData(0, 3, 0)]
    [InlineData(6, 4, 0)]
    public void A_depth_or_a_type_png_does_not_define_is_refused(int type, int bits, int width) =>
        Refused(PngFiles.Of(PngFiles.Header((uint)width, 8, bits, type), PngFiles.Chunk("IDAT", [1])), PdfImageFault.Damaged, width == 0 ? "pixels" : "does not define");

    [Theory]
    [MemberData(nameof(BadFiles))]
    public void Damaged_and_unknown_files_are_refused(string named, PdfImageFault fault, byte[] file) => Refused(file, fault, named);

    public static TheoryData<string, PdfImageFault, byte[]> BadFiles()
    {
        var header = PngFiles.Header(13, 11, 8, 2);
        var indexed = PngFiles.Header(13, 11, 8, 3);
        var data = PngFiles.Chunk("IDAT", PngFiles.Compressed([0]));
        var sound = PngFiles.Of(header, data);

        return new()
        {
            { "those of no JPEG", PdfImageFault.UnknownFormat, [.. sound[..4], 0x0A, .. sound[6..]] },
            { "those of no JPEG", PdfImageFault.UnknownFormat, sound[..7] },
            { "start with its header", PdfImageFault.Damaged, PngFiles.Signature },
            { "start with its header", PdfImageFault.Damaged, sound[..30] },
            { "start with its header", PdfImageFault.Damaged, PngFiles.Of(data, header) },
            { "start with its header", PdfImageFault.Damaged, PngFiles.Of(PngFiles.Chunk("IHDR", new byte[12]), data) },
            { "header's checksum", PdfImageFault.Damaged, PngFiles.Of(PngFiles.Header(13, 11, 8, 2, sound: false), data) },
            { "0 by 11 pixels", PdfImageFault.Damaged, PngFiles.Of(PngFiles.Header(0, 11, 8, 2), data) },
            { "13 by 0 pixels", PdfImageFault.Damaged, PngFiles.Of(PngFiles.Header(13, 0, 8, 2), data) },
            { "2147483648 by 11 pixels", PdfImageFault.Damaged, PngFiles.Of(PngFiles.Header(1u << 31, 11, 8, 2), data) },
            { "13 by 2147483648 pixels", PdfImageFault.Damaged, PngFiles.Of(PngFiles.Header(13, 1u << 31, 8, 2), data) },
            { "method", PdfImageFault.Unsupported, PngFiles.Of(PngFiles.Header(13, 11, 8, 2, interlace: 2), data) },
            { "method", PdfImageFault.Unsupported, PngFiles.Of(PngFiles.Header(13, 11, 8, 2, compression: 1), data) },
            { "method", PdfImageFault.Unsupported, PngFiles.Of(PngFiles.Header(13, 11, 8, 2, filter: 64), data) },
            { "holds no data", PdfImageFault.Damaged, PngFiles.Of(header) },
            { "holds no data", PdfImageFault.Damaged, PngFiles.Of(header, PngFiles.Chunk("IDAT", [])) },
            { "holds no data", PdfImageFault.Damaged, sound[..33] },
            { "holds no data", PdfImageFault.Damaged, [.. sound[..33], 0, 0, 0, 9, .. "tEXt"u8, 1] },
            { "palette is missing", PdfImageFault.Damaged, PngFiles.Of(indexed, data) },
            { "palette is missing", PdfImageFault.Damaged, PngFiles.Of(indexed, data, PngFiles.Chunk("PLTE", new byte[3])) },
            { "palette is 0 bytes", PdfImageFault.Damaged, PngFiles.Of(indexed, PngFiles.Chunk("PLTE", []), data) },
            { "palette is 4 bytes", PdfImageFault.Damaged, PngFiles.Of(indexed, PngFiles.Chunk("PLTE", new byte[4]), data) },
            { "palette is 771 bytes", PdfImageFault.Damaged, PngFiles.Of(indexed, PngFiles.Chunk("PLTE", new byte[771]), data) },
            { "palette's checksum", PdfImageFault.Damaged, PngFiles.Of(indexed, PngFiles.Chunk("PLTE", new byte[3], sound: false), data) },
            { "0x41424344", PdfImageFault.Unsupported, PngFiles.Of(header, PngFiles.Chunk("ABCD", [1]), data) },
        };
    }

    [Fact]
    public void Checksums_of_other_chunks_unknown_ones_and_a_suggested_palette_change_nothing()
    {
        var data = PngFiles.Compressed(PngFiles.Filtered(13, 11, 8, 2, PngFiles.Samples(13, 11, 8, 2)));
        var file = PngFiles.Of(
            PngFiles.Header(13, 11, 8, 2), PngFiles.Chunk("PLTE", new byte[4], sound: false), PngFiles.Chunk("abCd", [1]), PngFiles.Chunk("pHYs", [1]), PngFiles.Chunk("IDAT", data, sound: false));

        using var made = ImagePage.Of(file);

        made.Image.GetRawBytes().ToArray().Should().Equal(data);
        made.Codes.Should().Equal(PdfOperationCode.ImageResolutionAssumed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_file_cut_in_its_data_gives_what_it_holds_and_says_so(bool interlaced)
    {
        var samples = PngFiles.Samples(64, 64, 8, 2);
        var whole = File(64, 64, 8, 2, samples, interlaced);

        foreach (var cut in (ReadOnlySpan<int>)[whole.Length / 2, whole.Length - 12, whole.Length - 16, whole.Length - 5])
        {
            using var made = ImagePage.Of(whole[..cut]);

            // Told by the data where it is read: the last three cuts leave all of it.
            made.Codes.Contains(PdfOperationCode.ImageDataTruncated).Should().Be(!interlaced || cut == whole.Length / 2, $"cut at {cut}");
            made.Image.Dictionary.GetInteger(PdfName.Get("Height")).Should().Be(64);
        }
    }

    [Fact]
    public void What_the_data_of_samples_made_again_lacks_is_blank()
    {
        // Three rows of eleven, then data that ends, or that is none.
        var samples = PngFiles.Samples(13, 11, 8, 6);
        var filtered = PngFiles.Filtered(13, 11, 8, 6, samples);
        var rows = filtered[..(3 * 53)];
        byte[] colors = [.. Enumerable.Range(0, 13 * 11).SelectMany(i => i < 39 ? samples[(i * 4)..((i * 4) + 3)] : new byte[3])];

        foreach (var data in (byte[][])[PngFiles.Compressed(rows), [.. PngFiles.Compressed(rows)[..^6], 0xFF, 0xFF, 0xFF, 0xFF, 0xFF]])
        {
            using var made = ImagePage.Of(PngFiles.Of(PngFiles.Header(13, 11, 8, 6), PngFiles.Chunk("IDAT", data)));

            made.Image.Decode().Span[..(2 * 39)].ToArray().Should().Equal(colors[..(2 * 39)]);
            made.Image.Decode().Span[(3 * 39)..].ToArray().Should().Equal(colors[(3 * 39)..]);
            made.Codes.Should().StartWith([PdfOperationCode.ImageRewritten, PdfOperationCode.ImageDataTruncated]);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_wrong_checksum_after_the_data_loses_nothing(bool interlaced)
    {
        var samples = PngFiles.Samples(64, 64, 8, 6);
        var data = PngFiles.Compressed(PngFiles.Filtered(64, 64, 8, 6, samples, interlaced));
        data[^1] ^= 1;

        using var made = ImagePage.Of(PngFiles.Of(PngFiles.Header(64, 64, 8, 6, interlaced ? 1 : 0), PngFiles.Chunk("IDAT", data)));

        Holds(made, 64, 64, 8, 6, samples);
        made.Codes.Should().NotContain(PdfOperationCode.ImageDataTruncated);
    }

    [Theory]
    [InlineData(0x78, 0xBB)]
    [InlineData(0x77, 0x09)]
    [InlineData(0x78, 0x9D)]
    [InlineData(0x88, 0x1C)]
    public void Data_whose_header_png_does_not_allow_is_blank_and_reported(byte method, byte flags)
    {
        var data = PngFiles.Compressed(PngFiles.Filtered(13, 11, 8, 6, PngFiles.Samples(13, 11, 8, 6)));
        (data[0], data[1]) = (method, flags);

        using var made = ImagePage.Of(PngFiles.Of(PngFiles.Header(13, 11, 8, 6), PngFiles.Chunk("IDAT", data)));

        made.Image.Decode().ToArray().Should().OnlyContain(value => value == 0);
        made.Codes.Should().Contain(PdfOperationCode.ImageDataTruncated);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_decodes_before_damage_is_kept_however_the_file_is_read(bool interlaced)
    {
        // Rows that compress little, so that where the data is damaged says how many rows it held before.
        var samples = PngFiles.Samples(100, 100, 8, 6, most: 64);
        var reported = 0;
        var filtered = PngFiles.Filtered(100, 100, 8, 6, samples, interlaced);
        var whole = PngFiles.Compressed(filtered);

        for (var at = 100; at < whole.Length; at += 3001)
        {
            var data = whole.ToArray();
            data.AsSpan(at, 8).Fill(0xFF);
            var file = PngFiles.Of(PngFiles.Header(100, 100, 8, 6, interlaced ? 1 : 0), PngFiles.Chunk("IDAT", data));
            using var made = ImagePage.Of(file);
            using var trickled = ImagePage.Of([PdfAssemblyPart.FromImage(() => new UnsteadyStream(file, 1))]);

            var bytes = made.Image.Decode().ToArray();
            trickled.Bytes.Should().Equal(made.Bytes, $"damaged at {at}");
            reported += made.Codes.Contains(PdfOperationCode.ImageDataTruncated) ? 1 : 0;

            if (!interlaced)
            {
                // Rows the data held whole before the damage, one left out for what the inflater was ahead of.
                var rows = Math.Max(0, (at / 401) - 1);
                bytes[..(rows * 300)].Should().Equal(Colors(samples, 8, 6)[..(rows * 300)], $"damaged at {at}");
            }
        }

        reported.Should().BeGreaterThan(5, "most of the damage stops the decoding");
    }

    [Fact]
    public void Every_byte_before_the_damage_is_kept()
    {
        // The image whole, then a block of a type there is none of in place of the data's end.
        var samples = PngFiles.Samples(13, 11, 8, 6);

        using var made = ImagePage.Of(PngFiles.Of(PngFiles.Header(13, 11, 8, 6), PngFiles.Chunk("IDAT", Unended(PngFiles.Filtered(13, 11, 8, 6, samples)))));

        Holds(made, 13, 11, 8, 6, samples);
        made.Codes.Should().NotContain(PdfOperationCode.ImageDataTruncated);
    }

    [Fact]
    public void A_file_that_shrinks_while_its_damaged_data_is_read_again_fails_the_save()
    {
        // Fewer rows than the header says: reading goes on to the damage, then again from the start, over a file cut meanwhile.
        var file = PngFiles.Of(PngFiles.Header(300, 400, 8, 6), PngFiles.Chunk("IDAT", Unended(PngFiles.Filtered(300, 300, 8, 6, PngFiles.Samples(300, 300, 8, 6)))));

        for (var reads = 0; reads < 60; reads++)
        {
            UnsteadyStream? stream = null;
            using var document = new PdfReader().Open(ImagePage.Of(ImageFiles.Jpeg(96, 48, 3)).Bytes);
            document.Pages.InsertImage((PdfPageIndex)0, PdfImageSource.FromStream(() => stream = new UnsteadyStream(file, int.MaxValue)));
            stream!.EndAfter(reads);

            FluentActions.Invoking(() => document.Save(Stream.Null)).Should().Throw<EndOfStreamException>($"the file ends after {reads} reads of the save");
        }
    }

    [Fact]
    public void A_read_that_fails_leaves_nothing_of_it_in_the_next()
    {
        var samples = PngFiles.Samples(60, 60, 8, 6);
        var file = File(60, 60, 8, 6, samples, interlaced: true);

        for (var fails = 0; fails < 40; fails++)
        {
            UnsteadyStream? stream = null;
            using var document = new PdfReader().Open(ImagePage.Of(ImageFiles.Jpeg(96, 48, 3)).Bytes);
            document.Pages.InsertImage((PdfPageIndex)0, PdfImageSource.FromStream(() => stream = new UnsteadyStream(file, 400)));
            stream!.FailAfter(fails);
            var save = () => document.Save(new MemoryStream());

            save.Should().Throw<IOException>($"read {fails} of the save fails");
            stream.Failed.Should().BeTrue();

            using var output = new MemoryStream();
            _ = document.Save(output);
            using var saved = new PdfReader().Open(output.ToArray());
            ImagePage.ImageOf(saved.Pages[(PdfPageIndex)0]).Decode().ToArray().Should().Equal(Colors(samples, 8, 6), $"after failing at read {fails}");
        }
    }

    [Theory]
    [InlineData(6, 0)]
    [InlineData(6, 1)]
    public void Rows_too_long_to_hold_are_refused_by_the_guard(int type, int interlace)
    {
        // One row of 100,000 pixels: 400,000 bytes, under the bound alone and past it as many times as it is held.
        var file = PngFiles.Of(PngFiles.Header(100_000, 1, 8, type, interlace), PngFiles.Chunk("IDAT", PngFiles.Compressed(new byte[400_007])));

        var parts = new[] { PdfAssemblyPart.FromImage(() => new MemoryStream(file)) };
        var refused = () => ImagePage.Of(parts, Bounded(7_999_999));

        refused.Should().Throw<PdfLimitExceededException>().WithMessage("*MaxDecodedStreamLength*");
        ImagePage.Of(parts, Bounded(8_000_000)).Dispose();
    }

    [Fact]
    public void Rows_of_a_mask_are_counted_as_long_as_they_are()
    {
        // One bit a pixel in the file, a byte in the mask: 100,000 bytes a row.
        var part = PdfAssemblyPart.FromImage(() => new MemoryStream(File(100_000, 1, 1, 3, PngFiles.Samples(100_000, 1, 1, 3), false, PngFiles.Chunk("tRNS", [128]))));

        FluentActions.Invoking(() => ImagePage.Of([part], Bounded(1_999_999))).Should().Throw<PdfLimitExceededException>().WithMessage("*rows held*");
        ImagePage.Of([part], Bounded(2_000_000)).Dispose();
    }

    [Fact]
    public void Samples_of_64_MB_are_made_whatever_the_data_holds()
    {
        // 1,024 rows of 65,535 indexes and the byte that names their filter: 64 MB, and not one more.
        byte[] Sized(uint height) => PngFiles.Of(PngFiles.Header(65_535, height, 8, 3), PngFiles.Chunk("PLTE", [1, 2, 3]), PngFiles.Chunk("tRNS", [128]), PngFiles.Chunk("IDAT", PngFiles.Compressed([0, 1, 2])));

        using var image = ImageDocument.Open(PdfImageSource.FromStream(() => new MemoryStream(Sized(1024))), PdfImagePageOptions.Default, PdfReaderLimits.Default, default, check: false).Document;

        image.Pages.Count.Should().Be(1);
        Refused(Sized(1025), PdfImageFault.Damaged, "too short");
    }

    [Fact]
    public void Chunks_cut_or_of_another_length_say_nothing()
    {
        var samples = PngFiles.Samples(13, 11, 8, 2);
        byte[] cut = [.. PngFiles.Signature, .. PngFiles.Header(13, 11, 8, 2), .. PngFiles.Chunk("IDAT", PngFiles.Compressed(PngFiles.Filtered(13, 11, 8, 2, samples))), .. PngFiles.Chunk("tEXt", [65, 0, 66])[..^1]];

        using var text = ImagePage.Of(cut);
        using var sized = ImagePage.Of(File(13, 11, 8, 2, samples, false, PngFiles.Chunk("pHYs", [0, 0, 0x0B, 0x13, 0, 0, 0x0B, 0x13, 1, 0])));

        text.Codes.Should().Contain(PdfOperationCode.ImageDataTruncated).And.NotContain(PdfOperationCode.ImageMetadataStripped);
        sized.Codes.Should().Contain(PdfOperationCode.ImageResolutionAssumed);
        Refused([.. PngFiles.Signature, .. PngFiles.Header(13, 11, 8, 2)], PdfImageFault.Damaged, "ends before its last chunk, and holds no data");
    }

    [Fact]
    public void Data_that_lacks_its_last_byte_alone_is_reported()
    {
        using var made = ImagePage.Of(PngFiles.Of(PngFiles.Header(13, 11, 8, 6), PngFiles.Chunk("IDAT", PngFiles.Compressed(PngFiles.Filtered(13, 11, 8, 6, PngFiles.Samples(13, 11, 8, 6))[..^1]))));

        made.Codes.Should().Contain(PdfOperationCode.ImageDataTruncated);
    }

    [Fact]
    public void A_row_of_an_unknown_filter_is_read_as_unfiltered()
    {
        var file = PngFiles.Of(PngFiles.Header(2, 2, 8, 4), PngFiles.Chunk("IDAT", PngFiles.Compressed([9, 1, 2, 3, 4, 2, 1, 1, 1, 1])));

        using var made = ImagePage.Of(file);

        made.Image.Decode().ToArray().Should().Equal(1, 3, 2, 4);
        made.Image.Dictionary.GetStream(PdfName.Get("SMask"))!.Decode().ToArray().Should().Equal(2, 4, 3, 5);
    }

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void Samples_made_again_are_a_page_of_the_save_an_image_is_inserted_for(PdfSaveMode mode)
    {
        var samples = PngFiles.Samples(13, 11, 8, 6);
        using var document = new PdfReader().Open(ImagePage.Of(ImageFiles.Jpeg(96, 48, 3)).Bytes);
        document.Pages.InsertImage((PdfPageIndex)0, PdfImageSource.FromStream(() => new MemoryStream(File(13, 11, 8, 6, samples, interlaced: true))));
        var output = new MemoryStream();

        var saved = document.Save(output, new PdfSaveOptions { Mode = mode });

        using var read = new PdfReader().Open(output.ToArray());
        var image = ImagePage.ImageOf(read.Pages[(PdfPageIndex)0]);
        image.Decode().ToArray().Should().Equal(Colors(samples, 8, 6));
        ImagePage.Written(image.Dictionary.GetRaw(PdfName.Filter)).Should().Be("/FlateDecode");
        saved.Report.Entries.Select(entry => entry.Code).Should().Contain(PdfOperationCode.ImageRewritten);
    }

    [Fact]
    public void An_image_made_again_twice_is_written_once_and_the_same_bytes_each_time()
    {
        var file = File(33, 17, 16, 6, PngFiles.Samples(33, 17, 16, 6), interlaced: true);
        var part = PdfAssemblyPart.FromImage(() => new MemoryStream(file));

        using var one = ImagePage.Of([part, part]);
        using var other = ImagePage.Of([part, part]);

        other.Bytes.Should().Equal(one.Bytes);
        ImagePage.ImageOf(one.Document.Pages[(PdfPageIndex)1]).Should().BeSameAs(one.Image);
    }

    [Fact]
    public void A_file_whose_samples_are_made_again_and_that_changed_since_the_analysis_is_refused()
    {
        var current = File(13, 11, 8, 6, PngFiles.Samples(13, 11, 8, 6));
        var assembler = new PdfAssembler();
        var plan = assembler.Analyze([PdfAssemblyPart.FromImage(() => new MemoryStream(current))]);
        current = File(13, 11, 8, 6, new byte[13 * 11 * 4]);

        FluentActions.Invoking(() => assembler.Write(plan, new MemoryStream())).Should().Throw<ArgumentException>().WithMessage("*not the one analyzed*");
    }

    [Fact]
    public void Samples_made_as_they_are_read_give_the_same_bytes_wherever_a_read_starts()
    {
        // Read as a caller may, before any save: a piece in the middle, one before it, colors and opacity in turn.
        var samples = PngFiles.Samples(33, 17, 8, 6);
        var file = File(33, 17, 8, 6, samples, interlaced: true);
        using var image = ImageDocument.Open(PdfImageSource.FromStream(() => new MemoryStream(file)), PdfImagePageOptions.Default, PdfReaderLimits.Default, default).Document;
        var stream = ImagePage.ImageOf(image.Pages[(PdfPageIndex)0]);
        var mask = stream.Dictionary.GetStream(PdfName.Get("SMask"))!;
        var expected = Colors(samples, 8, 6);
        var buffer = new byte[100];

        foreach (var offset in (ReadOnlySpan<int>)[700, 20, 20, 120, 1650, 0])
        {
            Read(stream, offset).Should().Equal(expected.Skip(offset).Take(100));
            Read(mask, offset / 4).Should().Equal(samples.Where((_, i) => i % 4 == 3).Skip(offset / 4).Take(100));
        }

        byte[] Read(PdfStream from, int offset)
        {
            var whole = ReadOnlyMemory<byte>.Empty;
            var held = new List<byte>();

            while (held.Count < 100 && from.Data.ReadPiece(offset + held.Count, buffer.AsMemory(0, 100 - held.Count).ToArray(), ref whole) is { IsEmpty: false } piece)
            {
                held.AddRange(piece.Span);
            }

            return [.. held.Take(100)];
        }
    }

    [Fact]
    public void An_analysis_canceled_while_it_checks_an_images_data_stops()
    {
        using var canceled = new CancellationTokenSource();
        var file = File(2000, 2000, 8, 6, PngFiles.Samples(2000, 2000, 8, 6));
        var stream = new CancelingStream(file, canceled);

        FluentActions.Invoking(() => new PdfAssembler().Analyze([PdfAssemblyPart.FromImage(() => stream)], cancellationToken: canceled.Token)).Should().Throw<OperationCanceledException>();
        stream.Total.Should().BeLessThan(file.Length / 2);
    }

    private static PdfAssemblyOptions Bounded(int length) => new() { ReaderOptions = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = length } } };

    private static byte[] File(int width, int height, int bits, int type, byte[] samples, bool interlaced = false, params byte[][] chunks) =>
        PngFiles.File(width, height, bits, type, samples, interlaced, type == 3 ? [PngFiles.Chunk("PLTE", Palette), .. chunks] : chunks);

    /// <summary>Gives the samples of an image without those that are opacities.</summary>
    private static byte[] Colors(byte[] samples, int bits, int type)
    {
        var (count, bytes) = (PngFiles.Channels(type), bits / 8);
        return type is 4 or 6 ? [.. samples.Where((_, i) => i / bytes % count != count - 1)] : samples;
    }

    private static void Holds(ImagePage made, int width, int height, int bits, int type, byte[] samples)
    {
        var what = $"type {type}, {bits} bits, {width} by {height}";
        made.Image.Decode().ToArray().Should().Equal(Colors(samples, bits, type), what);
        made["Width"].Should().Be(width.ToString(CultureInfo.InvariantCulture));
        made["Height"].Should().Be(height.ToString(CultureInfo.InvariantCulture));
        made["BitsPerComponent"].Should().Be(bits.ToString(CultureInfo.InvariantCulture));
        made["ColorSpace"].Should().StartWith(type switch { 0 or 4 => "/DeviceGray", 3 => "[/Indexed", _ => "/DeviceRGB" });
        made.Document.Diagnostics.Should().BeEmpty(what);
        var mask = made.Image.Dictionary.GetStream(PdfName.Get("SMask"));

        if (type is 4 or 6)
        {
            var (count, bytes) = (PngFiles.Channels(type), bits / 8);
            mask.Should().NotBeNull();
            mask!.Decode().ToArray().Should().Equal(samples.Where((_, i) => i / bytes % count == count - 1), what);
            ImagePage.Written(mask.Dictionary.GetRaw(PdfName.Get("ColorSpace"))).Should().Be("/DeviceGray");
        }
        else
        {
            mask.Should().BeNull();
        }
    }

    /// <summary>Compresses <paramref name="data"/> in blocks none of which is the last, followed by one of a type there is none of.</summary>
    private static byte[] Unended(byte[] data)
    {
        using var output = new MemoryStream();
        using var zlib = new System.IO.Compression.ZLibStream(output, System.IO.Compression.CompressionLevel.Optimal);
        zlib.Write(data);
        zlib.Flush();
        return [.. output.ToArray(), 0xFF, 0xFF, 0xFF, 0xFF];
    }

    private static void Refused(byte[] file, PdfImageFault fault, string named, PdfImagePageOptions? options = null)
    {
        var analyze = () => new PdfAssembler().Analyze([PdfAssemblyPart.FromImage(() => new MemoryStream(file), options)]);

        analyze.Should().Throw<PdfImageException>().WithMessage($"*{named}*").Which.Fault.Should().Be(fault);
    }

    /// <summary>A file that cancels a source once a tenth of it was read.</summary>
    /// <summary>A file that says where each of its reads started.</summary>
    private sealed class StartsStream(byte[] bytes) : MemoryStream(bytes)
    {
        public List<long> Starts { get; } = [];

        public override int Read(Span<byte> buffer)
        {
            var array = new byte[buffer.Length];
            var read = Read(array, 0, array.Length);
            array.AsSpan(0, read).CopyTo(buffer);
            return read;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            Starts.Add(Position);
            return base.Read(buffer, offset, count);
        }
    }

    private sealed class CancelingStream(byte[] bytes, CancellationTokenSource source) : MemoryStream(bytes)
    {
        public long Total { get; private set; }

        public override int Read(Span<byte> buffer) => Counted(base.Read(buffer));

        public override int Read(byte[] buffer, int offset, int count) => Counted(base.Read(buffer, offset, count));

        private int Counted(int read)
        {
            Total += read;

            if (Total > Length / 10)
            {
                source.Cancel();
            }

            return read;
        }
    }
}
