using System.Buffers.Binary;
using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Images;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using static AdCodicem.Pdf.TestSupport.TiffFile;
using Field = (int Tag, int Type, long[] Values);

namespace AdCodicem.Pdf.Tests;

/// <summary>#1119: what the pages of a TIFF file take from its directories, and which files are refused.</summary>
public class TiffPageTests
{
    private const int
        NewSubfileType = 254, SubfileType = 255, Width = 256, Height = 257, Bits = 258, Compression = 259, Photometric = 262,
        StripOffsets = 273, Orientation = 274, Samples = 277, RowsPerStrip = 278, StripByteCounts = 279, XResolution = 282,
        YResolution = 283, Planar = 284, T4Options = 292, ResolutionUnit = 296, Predictor = 317, ColorMap = 320, TileWidth = 322,
        TileLength = 323, TileOffsets = 324, TileByteCounts = 325, InkSet = 332, SampleFormat = 339, JpegTables = 347, Icc = 34675;

    private static readonly PdfImagePageOptions TrueSize = new() { PageSize = PdfImagePageSize.TrueSize };
    private static readonly byte[] Data = [0x26, 0xA1, 0x5B, 0x37, 0x10];

    /// <summary>The fields of a frame of 144 by 72 at 144 dots an inch, in one strip of <see cref="Data"/>, those given put over them.</summary>
    private static Field[] Fields(TiffFile file, params Field[] over) => Fields(file, Data, over);

    private static Field[] Fields(TiffFile file, byte[] data, params Field[] over)
    {
        var fields = new List<Field>
        {
            Shorts(Width, 144), Shorts(Height, 72), Shorts(Compression, 4), Shorts(Photometric, 0), Longs(StripOffsets, file.Put(data)),
            Longs(StripByteCounts, data.Length), Fraction(XResolution, 144), Fraction(YResolution, 144),
        };

        foreach (var field in over)
        {
            _ = fields.RemoveAll(other => other.Tag == field.Tag);
            fields.Add(field);
        }

        // A field of no value stands for one left out.
        return [.. fields.Where(field => field.Values.Length > 0).OrderBy(field => field.Tag)];
    }

    private static byte[] One(params Field[] over) => One(Data, over);

    private static byte[] One(byte[] data, params Field[] over)
    {
        var file = new TiffFile();
        return file.Directory(Fields(file, data, over)).ToArray();
    }

    private static Field Without(int tag) => (tag, 3, []);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_fax_frame_is_a_page_whose_image_is_its_strip(bool little)
    {
        var file = new TiffFile(little);
        _ = file.Directory(Fields(file));

        using var made = ImagePage.Of(file.ToArray());

        made.Image.GetRawBytes().ToArray().Should().Equal(Data);
        (made["Filter"], made["Width"], made["Height"], made["BitsPerComponent"], made["ColorSpace"], made["Decode"])
            .Should().Be(("/CCITTFaxDecode", "144", "72", "1", "/DeviceGray", null));
        made["DecodeParms"].Should().Be("<</K -1 /EndOfBlock false /Columns 144 /Rows 72>>");
        (made.Page.MediaBox.Width, made.Page.MediaBox.Height).Should().Be((72, 36));
        made.Matrix.Should().Equal(72, 0, 0, 36, 0, 0);
        made.Report.Entries.Should().BeEmpty();
    }

    [Theory]
    [InlineData(2, 0, "/K 0 /EncodedByteAlign true /EndOfBlock false")]
    [InlineData(3, 0, "/K 0 /EndOfBlock false")]
    [InlineData(3, 1, "/K 1 /EndOfBlock false")]
    [InlineData(3, 4, "/K 0 /EndOfBlock false")] // End-of-line codes that end on a byte: zeros before them, which any reader passes.
    [InlineData(4, 1, "/K -1 /EndOfBlock false")] // The options of another coding.
    public void Each_fax_coding_has_its_parameters(int compression, int options, string parameters)
    {
        using var made = ImagePage.Of(One(Shorts(Compression, compression), Longs(T4Options, options)));

        made["DecodeParms"].Should().Be($"<<{parameters} /Columns 144 /Rows 72>>");
    }

    [Theory]
    [InlineData(new byte[] { 0x00, 0x1A, 0x55 }, true)]
    [InlineData(new byte[] { 0x00, 0x01, 0x55 }, true)]
    [InlineData(new byte[] { 0x00, 0x00, 0x80 }, true)]
    [InlineData(new byte[] { 0x00, 0x00, 0x00, 0x01 }, true)]
    [InlineData(new byte[] { 0x00, 0x20, 0x55 }, false)] // Ten zeros.
    [InlineData(new byte[] { 0x35, 0x00, 0x1A }, false)]
    [InlineData(new byte[] { 0x00, 0x00, 0x00, 0x00, 0x01 }, false)]
    [InlineData(new byte[] { 0x00 }, false)]
    public void A_group_3_strip_that_starts_with_an_end_of_line_says_so(byte[] data, bool said)
    {
        using var made = ImagePage.Of(One(data, Shorts(Compression, 3)));

        made["DecodeParms"].Should().Be($"<<{(said ? "/EndOfLine true " : string.Empty)}/K 0 /EndOfBlock false /Columns 144 /Rows 72>>");
    }

    [Fact]
    public void A_fax_that_counts_from_black_is_not_printed_as_its_negative()
    {
        using var made = ImagePage.Of(One(Shorts(Photometric, 1)));

        made["DecodeParms"].Should().Be("<</K -1 /EndOfBlock false /BlackIs1 true /Columns 144 /Rows 72>>");
        made["Decode"].Should().BeNull();
    }

    [Theory]
    [InlineData(5, 1, 8, 1, "/LZWDecode", null, "/DeviceGray", null)]
    [InlineData(5, 0, 4, 1, "/LZWDecode", null, "/DeviceGray", "[1 0]")]
    [InlineData(8, 2, 8, 2, "/FlateDecode", "<</Predictor 2 /Colors 3 /BitsPerComponent 8 /Columns 144>>", "/DeviceRGB", null)]
    [InlineData(32946, 5, 8, 2, "/FlateDecode", "<</Predictor 2 /Colors 4 /BitsPerComponent 8 /Columns 144>>", "/DeviceCMYK", null)]
    [InlineData(8, 1, 16, 2, "/FlateDecode", "<</Predictor 2 /Colors 1 /BitsPerComponent 16 /Columns 144>>", "/DeviceGray", null)]
    [InlineData(4, 0, 1, 2, "/CCITTFaxDecode", "<</K -1 /EndOfBlock false /Columns 144 /Rows 72>>", "/DeviceGray", null)] // No predictor.
    public void Each_coding_of_samples_has_its_filter_and_its_colors(int compression, int photometric, int bits, int predictor, string filter, string? parameters, string space, string? decode)
    {
        var count = photometric switch { 2 => 3, 5 => 4, _ => 1 };

        using var made = ImagePage.Of(One(
            Shorts(Compression, compression), Shorts(Photometric, photometric), Shorts(Bits, [.. Enumerable.Repeat((long)bits, count)]),
            Shorts(Samples, count), Shorts(Predictor, predictor)));

        made.Image.GetRawBytes().ToArray().Should().Equal(Data);
        (made["Filter"], made["DecodeParms"], made["ColorSpace"], made["Decode"], made["BitsPerComponent"])
            .Should().Be((filter, parameters, space, decode, bits.ToString(CultureInfo.InvariantCulture)));
        made.Document.Version.Should().Be(bits == 16 ? PdfVersion.Pdf15 : PdfVersion.Pdf14);
    }

    [Theory]
    [InlineData(new byte[] { 2, 7, 8, 9, 0xFE, 5 }, new byte[] { 2, 7, 8, 9, 0xFE, 5, 128 })]
    [InlineData(new byte[] { 128, 0, 7, 128, 128, 0xFF, 128 }, new byte[] { 0, 7, 0xFF, 128, 128 })] // The last but one is the byte repeated.
    [InlineData(new byte[] { 1, 128, 128, 128 }, new byte[] { 1, 128, 128, 128 })] // Two that are samples, one that does nothing.
    [InlineData(new byte[] { 5, 7, 8 }, new byte[] { 5, 7, 8, 128 })] // Cut within a run.
    public void Packbits_loses_the_bytes_that_do_nothing_and_ends_as_run_lengths_do(byte[] data, byte[] expected)
    {
        using var made = ImagePage.Of(One(data, Shorts(Compression, 32773), Shorts(Bits, 8), Shorts(Photometric, 1)));

        made["Filter"].Should().Be("/RunLengthDecode");
        made.Image.GetRawBytes().ToArray().Should().Equal(expected);
    }

    [Theory]
    [InlineData(257, "00FF80")] // 16 bits a color, as the format has it.
    [InlineData(1, "00FF80")] // 8, as old writers do.
    public void A_palette_becomes_indexed_colors(int scale, string first)
    {
        long[] map = [0, 1, 2, 3, 255, 5, 6, 7, 128, 9, 10, 11];

        using var made = ImagePage.Of(One(Shorts(Compression, 5), Shorts(Bits, 2), Shorts(Photometric, 3), Shorts(ColorMap, [.. map.Select(value => value * scale)])));

        made["ColorSpace"].Should().Be($"[/Indexed /DeviceRGB 3 <{first}01050902060A03070B>]");
    }

    [Theory]
    [InlineData(2, 3, "RGB", "/DeviceRGB")]
    [InlineData(1, 1, "GRAY", "/DeviceGray")]
    public void A_profile_says_the_colors_over_the_device_space(int photometric, int count, string kind, string alternate)
    {
        var profile = ImageFiles.Icc(kind);

        using var made = ImagePage.Of(One(
            Shorts(Compression, 5), Shorts(Bits, [.. Enumerable.Repeat(8L, count)]), Shorts(Photometric, photometric), Shorts(Samples, count), Bytes(Icc, profile)));

        var space = (PdfArray)made.Image.Dictionary.Get(PdfName.Get("ColorSpace"))!;
        var stream = (PdfStream)space[1].Resolve()!;
        ImagePage.Written(space[0]).Should().Be("/ICCBased");
        stream.Decode().ToArray().Should().Equal(profile);
        ImagePage.Written(stream.Dictionary.GetRaw(PdfName.Get("Alternate"))).Should().Be(alternate);
        made.Codes.Should().BeEmpty();
    }

    [Fact]
    public void A_palette_with_a_profile_is_indexed_over_it()
    {
        using var made = ImagePage.Of(One(Shorts(Compression, 5), Shorts(Photometric, 3), Shorts(ColorMap, 0, 65535, 0, 65535, 0, 65535), Bytes(Icc, ImageFiles.Icc("RGB"))));

        var space = (PdfArray)made.Image.Dictionary.Get(PdfName.Get("ColorSpace"))!;
        (ImagePage.Written(space[0]), ImagePage.Written(space[2]), ImagePage.Written(space[3])).Should().Be(("/Indexed", "1", "<000000FFFFFF>"));
        ImagePage.Written(((PdfArray)space[1].Resolve()!)[0]).Should().Be("/ICCBased");
    }

    [Fact]
    public void A_profile_of_other_colors_or_past_the_end_is_not_used_and_said()
    {
        using var other = ImagePage.Of(One(Bytes(Icc, ImageFiles.Icc("RGB"))));
        using var past = ImagePage.Of(One((Icc, 4, [.. new long[40]])) is var file ? Patched(file, Icc, 0x7FFFFFF0) : file);

        other.Codes.Should().Equal(PdfOperationCode.ImageColorProfileIgnored);
        past.Codes.Should().Equal(PdfOperationCode.ImageColorProfileIgnored);
        past.Report.Entries[0].Message.Should().Contain("past the end of the file");
        past["ColorSpace"].Should().Be("/DeviceGray");
    }

    /// <summary>Gives <paramref name="file"/>, big-endian, with the value of <paramref name="tag"/> in its only directory replaced.</summary>
    private static byte[] Patched(byte[] file, int tag, uint value)
    {
        var at = (int)BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(4)) + 2;

        while (BinaryPrimitives.ReadUInt16BigEndian(file.AsSpan(at)) != tag)
        {
            at += 12;
        }

        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(at + 8), value);
        return file;
    }

    [Fact]
    public void Strips_are_images_one_under_another()
    {
        var file = new TiffFile();
        var (a, b, c) = (file.Put(1, 2, 3), file.Put(4, 5), file.Put(6));
        _ = file.Directory(Fields(file, Shorts(RowsPerStrip, 32), Longs(StripOffsets, a, b, c), Shorts(StripByteCounts, 3, 2, 1)));

        using var made = ImagePage.Of(file.ToArray());

        Images(made).Should().Equal(
            ("Im0", "144", "32", "<</K -1 /EndOfBlock false /Columns 144 /Rows 32>>", "010203"),
            ("Im1", "144", "32", "<</K -1 /EndOfBlock false /Columns 144 /Rows 32>>", "0405"),
            ("Im2", "144", "8", "<</K -1 /EndOfBlock false /Columns 144 /Rows 8>>", "06"));
        ImagePage.Content(made.Page).Should().Be("q 72 0 0 16 0 20 cm /Im0 Do Q\nq 72 0 0 16 0 4 cm /Im1 Do Q\nq 72 0 0 4 0 0 cm /Im2 Do Q");
    }

    [Fact]
    public void Tiles_stand_in_rows_and_are_cut_at_the_edges_of_the_frame()
    {
        var file = new TiffFile();
        var at = file.Put(1, 2, 3, 4, 5, 6);
        _ = file.Directory(Fields(
            file, Without(StripOffsets), Without(StripByteCounts), Shorts(TileWidth, 64), Shorts(TileLength, 48),
            Longs(TileOffsets, at, at + 1, at + 2, at + 3, at + 4, at + 5), Shorts(TileByteCounts, 1, 1, 1, 1, 1, 1)));

        using var made = ImagePage.Of(file.ToArray(), PdfImagePageOptions.Default with { PageSize = PdfImagePageSize.Fit(new PdfRectangle(0, 0, 92, 56), 10) });

        Images(made).Select(image => (image.Width, image.Height, image.Data)).Should().Equal(
            ("64", "48", "01"), ("64", "48", "02"), ("64", "48", "03"), ("64", "48", "04"), ("64", "48", "05"), ("64", "48", "06"));
        ImagePage.Content(made.Page).Split('\n').Should().Equal(
            "q 10 10 72 36 re W n",
            "q 32 0 0 24 10 22 cm /Im0 Do Q", "q 32 0 0 24 42 22 cm /Im1 Do Q", "q 32 0 0 24 74 22 cm /Im2 Do Q",
            "q 32 0 0 24 10 -2 cm /Im3 Do Q", "q 32 0 0 24 42 -2 cm /Im4 Do Q", "q 32 0 0 24 74 -2 cm /Im5 Do Q",
            "Q");
    }

    [Fact]
    public void Strips_follow_the_orientation_of_their_frame()
    {
        var file = new TiffFile();
        var at = file.Put(1, 2);
        _ = file.Directory(Fields(file, Shorts(RowsPerStrip, 36), Longs(StripOffsets, at, at + 1), Shorts(StripByteCounts, 1, 1), Shorts(Orientation, 6)));

        using var made = ImagePage.Of(file.ToArray());

        // Turned a quarter clockwise, the first rows stored are on the right.
        (made.Page.MediaBox.Width, made.Page.MediaBox.Height).Should().Be((36, 72));
        ImagePage.Content(made.Page).Should().Be("q 0 -72 18 0 18 72 cm /Im0 Do Q\nq 0 -72 18 0 0 72 cm /Im1 Do Q");
    }

    [Fact]
    public void Strips_of_the_same_data_are_one_image()
    {
        var file = new TiffFile();
        var at = file.Put(1, 2);
        _ = file.Directory(Fields(file, Shorts(RowsPerStrip, 24), Longs(StripOffsets, at, at + 1, at), Shorts(StripByteCounts, 1, 1, 1)));

        using var made = ImagePage.Of(file.ToArray());

        Images(made).Should().HaveCount(2);
        ImagePage.Content(made.Page).Should().Be("q 72 0 0 12 0 24 cm /Im0 Do Q\nq 72 0 0 12 0 12 cm /Im1 Do Q\nq 72 0 0 12 0 0 cm /Im0 Do Q");
    }

    [Theory]
    [InlineData(4, 1, 1)] // Copied as they are.
    [InlineData(4, 1, 2)] // The bits of their bytes reversed.
    [InlineData(1, 8, 1)] // Compressed.
    public void Strips_exchanged_between_the_analysis_and_the_write_are_refused(int compression, int bits, int order)
    {
        var current = Strips(compression, bits, order, 0, 1);
        var assembler = new PdfAssembler();
        var plan = assembler.Analyze([PdfAssemblyPart.FromImage(() => new MemoryStream(current))]);

        _ = assembler.Write(plan, new MemoryStream());
        current = Strips(compression, bits, order, 1, 0);

        FluentActions.Invoking(() => assembler.Write(plan, new MemoryStream())).Should().Throw<ArgumentException>().WithMessage("*not the one analyzed*");
    }

    [Theory]
    [InlineData(4, 1, 1)]
    [InlineData(4, 1, 2)]
    [InlineData(1, 8, 1)]
    public void Strips_two_files_hold_in_another_order_are_written_once(int compression, int bits, int order)
    {
        PdfAssemblyPart Part(int first, int second) => PdfAssemblyPart.FromImage(() => new MemoryStream(Strips(compression, bits, order, first, second)));

        using var made = ImagePage.Of([Part(0, 1), Part(0, 1), Part(1, 0)]);

        made.Document.Pages.SelectMany(page => page.Resources!.GetDictionary(PdfName.XObject)!.Select(entry => entry.Value.Resolve())).Distinct().Should().HaveCount(2);
    }

    /// <summary>A frame of 8 by 2 in two strips of one row and one length, which its directory names in the order given.</summary>
    private static byte[] Strips(int compression, int bits, int order, int first, int second)
    {
        var file = new TiffFile();
        var at = file.Put([.. Enumerable.Range(1, 16).Select(value => (byte)value)]);
        return file.Directory(Fields(
            file, Shorts(Width, 8), Shorts(Height, 2), Shorts(Bits, bits), Shorts(Compression, compression), Shorts(266, order), Shorts(RowsPerStrip, 1),
            Longs(StripOffsets, at + (8 * first), at + (8 * second)), Longs(StripByteCounts, 8, 8))).ToArray();
    }

    [Fact]
    public void A_strip_two_frames_read_otherwise_is_not_shared()
    {
        var file = new TiffFile();
        var at = file.Put(1, 7, 8, 128);
        Field[] fields = [Shorts(Bits, 8), Longs(StripOffsets, at), Longs(StripByteCounts, 4)];
        _ = file.Directory(Fields(file, [.. fields, Shorts(Compression, 5)])).Directory(Fields(file, [.. fields, Shorts(Compression, 32773)]));

        using var made = ImagePage.Of([.. file.ToArray(), .. new byte[64]]);

        made.Document.Pages.Select(page => Convert.ToHexString(ImagePage.ImageOf(page).GetRawBytes().Span)).Should().Equal("01070880", "01070880");
        made.Document.Pages.Select(page => ImagePage.Written(ImagePage.ImageOf(page).Dictionary.GetRaw(PdfName.Filter))).Should().Equal("/LZWDecode", "/RunLengthDecode");
    }

    [Fact]
    public void A_jpeg_strip_named_many_times_is_read_once()
    {
        // 20,000 tiles of one strip of 10,000 segments: walked for each, two hundred million of them.
        var strip = ImageFiles.Jpeg(16, 16, 3, [.. Enumerable.Repeat(ImageFiles.Segment(0xDB), 10_000)]);
        var file = new TiffFile();
        var at = file.Put(strip);
        _ = file.Directory(
        [
            .. Fields(file, [.. Jpeg(6), Without(StripOffsets), Without(StripByteCounts), Longs(Width, 16 * 200), Longs(Height, 16 * 100)]),
            Shorts(TileWidth, 16), Shorts(TileLength, 16), Longs(TileOffsets, [.. Enumerable.Repeat((long)at, 20_000)]), Longs(TileByteCounts, [.. Enumerable.Repeat((long)strip.Length, 20_000)]),
        ]);
        var bytes = file.ToArray();
        var source = new CountingStream(bytes);

        using var made = ImageDocument.Open(PdfImageSource.FromStream(() => source), PdfImagePageOptions.Default, PdfReaderLimits.Default, TestContext.Current.CancellationToken).Document;

        Images(made.Pages[(PdfPageIndex)0]).Should().ContainSingle();
        source.Total.Should().BeLessThan(10 * bytes.Length);
    }

    /// <summary>A file that counts the bytes read of it.</summary>
    private sealed class CountingStream(byte[] bytes) : MemoryStream(bytes)
    {
        public long Total { get; private set; }

        // A read into a span comes here too, as it does for any class derived from MemoryStream.
        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = base.Read(buffer, offset, count);
            Total += read;
            return read;
        }
    }

    [Fact]
    public void A_jpeg_strip_takes_the_tables_its_frame_shares()
    {
        byte[] tables = [0xFF, 0xD8, .. ImageFiles.Segment(0xDB, 1, 2), .. ImageFiles.Segment(0xC4, 3), 0xFF, 0xD9];
        var strip = ImageFiles.Jpeg(144, 72, 3);

        using var transformed = ImagePage.Of(One(strip, Jpeg(6, tables)));
        using var plain = ImagePage.Of(One(strip, Jpeg(2, tables)));
        using var whole = ImagePage.Of(One(strip, Jpeg(6)));

        byte[] spliced = [0xFF, 0xD8, .. tables[2..^2], .. strip[2..]];
        transformed.Image.GetRawBytes().ToArray().Should().Equal(spliced);
        plain.Image.GetRawBytes().ToArray().Should().Equal(spliced);
        whole.Image.GetRawBytes().ToArray().Should().Equal(strip);
        (transformed["Filter"], transformed["ColorSpace"], transformed["DecodeParms"]).Should().Be(("/DCTDecode", "/DeviceRGB", null));
        plain["DecodeParms"].Should().Be("<</ColorTransform 0>>");
    }

    [Fact]
    public void Tables_without_their_end_marker_are_taken_whole()
    {
        byte[] tables = [0xFF, 0xD8, .. ImageFiles.Segment(0xDB, 1, 2)];
        var strip = ImageFiles.Jpeg(144, 72, 3);

        using var made = ImagePage.Of(One(strip, Jpeg(6, tables)));

        made.Image.GetRawBytes().ToArray().Should().Equal([.. tables, .. strip[2..]]);
    }

    [Fact]
    public void A_jpeg_strip_is_drawn_at_the_size_it_states()
    {
        // A last strip coded as high as the others: its rows past the frame are not shown.
        var (file, strip) = (new TiffFile(), ImageFiles.Jpeg(144, 48, 3));
        var at = (file.Put(strip), file.Put(strip));
        _ = file.Directory(Fields(file, [.. Jpeg(6), Shorts(RowsPerStrip, 48), Longs(StripOffsets, at.Item1, at.Item2), Shorts(StripByteCounts, strip.Length, strip.Length)]));

        using var made = ImagePage.Of(file.ToArray());

        Images(made).Select(image => image.Height).Should().Equal("48", "48");
        ImagePage.Content(made.Page).Should().Be("q 0 0 72 36 re W n\nq 72 0 0 24 0 12 cm /Im0 Do Q\nq 72 0 0 24 0 -12 cm /Im1 Do Q\nQ");
    }

    [Fact]
    public void Stripping_leaves_out_the_metadata_of_a_jpeg_strip_alone()
    {
        byte[][] segments = [ImageFiles.Segment(0xFE, 65), ImageFiles.Adobe(1), ImageFiles.Exif(6)];
        var strip = ImageFiles.Jpeg(144, 72, 3, segments);
        var file = One(strip, Jpeg(6));

        using var kept = ImagePage.Of(file);
        using var stripped = ImagePage.Of(file, PdfImagePageOptions.Default with { Metadata = PdfImageMetadataPolicy.Strip });

        kept.Image.GetRawBytes().ToArray().Should().Equal(strip);
        stripped.Image.GetRawBytes().ToArray().Should().Equal(ImageFiles.Jpeg(144, 72, 3, segments[1]));
        stripped.Codes.Should().Equal(PdfOperationCode.ImageMetadataStripped);
    }

    [Fact]
    public void Each_frame_is_a_page_and_smaller_copies_are_none()
    {
        var file = new TiffFile();
        _ = file.Directory(Fields(file, [1], Longs(NewSubfileType, 2)));
        _ = file.Directory(Fields(file, [2], Longs(NewSubfileType, 1)));
        _ = file.Directory(Fields(file, [3], Shorts(SubfileType, 1), Shorts(Width, 72)));
        _ = file.Directory(Fields(file, [4], Shorts(SubfileType, 2)));
        _ = file.Directory(Fields(file, [5], Longs(NewSubfileType, 4)));

        using var made = ImagePage.Of(file.ToArray());

        made.Document.Pages.Select(page => (page.MediaBox.Width, ImagePage.ImageOf(page).GetRawBytes().ToArray()[0])).Should().Equal((72, 1), (36, 3));
        made.Codes.Should().Equal(PdfOperationCode.ImageFramesSkipped);
        made.Report.Entries[0].Message.Should().StartWith("3 frames");
    }

    [Fact]
    public void Frames_a_collation_moves_are_each_reported_at_the_page_they_become()
    {
        var file = new TiffFile();
        var fields = Fields(file, Without(XResolution), Without(YResolution));
        var bytes = file.Directory(fields).Directory(fields).ToArray();
        PdfAssemblyPart Part() => PdfAssemblyPart.FromImage(() => new MemoryStream(bytes));

        using var made = ImagePage.Of([Part(), Part()], new PdfAssemblyOptions { PageOrder = PdfPageOrder.Collate() });

        made.Report.Entries.Select(entry => ((int?)entry.PageIndex, entry.Part)).Should().Equal((0, 0), (2, 0), (1, 1), (3, 1));
    }

    [Fact]
    public void What_is_said_of_a_whole_file_a_collation_moves_is_at_the_first_page_taken_of_it()
    {
        // Two frames and a smaller copy, after a document of two pages, a page of each in turn.
        var file = new TiffFile();
        var fields = Fields(file);
        var bytes = file.Directory(fields).Directory(fields).Directory(Fields(file, Longs(NewSubfileType, 1))).ToArray();
        using var pages = ImagePage.Of([PdfAssemblyPart.FromImage(() => new MemoryStream(bytes))]);

        using var made = ImagePage.Of([PdfAssemblyPart.FromDocument(pages.Document), PdfAssemblyPart.FromImage(() => new MemoryStream(bytes))], new PdfAssemblyOptions { PageOrder = PdfPageOrder.Collate() });

        made.Report.Entries.Select(entry => (entry.Code, (int?)entry.PageIndex, entry.Part)).Should().Equal((PdfOperationCode.ImageFramesSkipped, 1, 1));
    }

    [Fact]
    public void A_smaller_copy_made_a_page_is_held_to_the_guard()
    {
        var file = One(Longs(NewSubfileType, 1));

        FluentActions.Invoking(() => Open(file, 8)).Should().Throw<PdfLimitExceededException>();
        Open(file, 9).Document.Dispose();
    }

    [Fact]
    public void A_directory_right_after_the_header_is_read()
    {
        var file = new TiffFile();
        _ = file.Directory(Shorts(Width, 8), Shorts(Height, 1), Shorts(Compression, 4), Shorts(Photometric, 0), Longs(StripOffsets, 200), Longs(StripByteCounts, 1));
        _ = file.Put(new byte[200 - file.Length]);
        _ = file.Put(7);

        using var made = ImagePage.Of(file.ToArray());

        made.Image.GetRawBytes().ToArray().Should().Equal(7);
    }

    [Theory]
    [InlineData(0xFF, 0xD8, 0xFF, 0xD9)]
    [InlineData]
    public void Tables_that_hold_none_leave_the_strips_as_they_are(params int[] tables)
    {
        // Of no value at all, the field is there, and says nothing.
        var strip = ImageFiles.Jpeg(144, 72, 3);
        var file = new TiffFile();
        var bytes = file.Directory([.. Fields(file, strip, Jpeg(6)), Bytes(JpegTables, [.. tables.Select(value => (byte)value)])]).ToArray();

        using var made = ImagePage.Of(bytes);

        made.Image.GetRawBytes().ToArray().Should().Equal(strip);
        made.Codes.Should().BeEmpty();
    }

    [Fact]
    public void Strips_of_no_rows_are_one_strip()
    {
        using var made = ImagePage.Of(One(Shorts(RowsPerStrip, 0)));

        Images(made).Should().ContainSingle().Which.Height.Should().Be("72");
    }

    [Fact]
    public void Metadata_strips_share_is_counted_once()
    {
        var strip = ImageFiles.Jpeg(144, 36, 3, ImageFiles.Segment(0xFE, 65));
        var file = new TiffFile();
        var at = file.Put(strip);
        var bytes = file.Directory(Fields(file, [.. Jpeg(6), Shorts(RowsPerStrip, 36), Longs(StripOffsets, at, at), Longs(StripByteCounts, strip.Length, strip.Length)])).ToArray();

        using var made = ImagePage.Of(bytes, PdfImagePageOptions.Default with { Metadata = PdfImageMetadataPolicy.Strip });

        made.Report.Entries.Single(entry => entry.Code == PdfOperationCode.ImageMetadataStripped).Message.Should().StartWith("5 bytes");
    }

    [Fact]
    public void A_strip_without_a_length_ends_where_the_directory_after_it_starts()
    {
        // The first directory is before the strip, and the second right after it.
        var file = new TiffFile();
        _ = file.Directory(Fields(file, Longs(StripOffsets, 300), Without(StripByteCounts)));
        _ = file.Put(new byte[300 - file.Length]);
        _ = file.Put(5, 6);
        _ = file.Directory(Shorts(Width, 1));

        using var made = ImagePage.Of(file.ToArray());

        made.Image.GetRawBytes().ToArray().Should().Equal(5, 6);
    }

    [Theory]
    [InlineData(new byte[] { 1, 7, 8, 128 }, false)]
    [InlineData(new byte[] { 1, 7, 8, 128, 128 }, true)]
    public void Packbits_is_said_rewritten_where_it_loses_more_than_its_end(byte[] data, bool said)
    {
        using var made = ImagePage.Of(One(data, Shorts(Compression, 32773), Shorts(Bits, 8), Shorts(Photometric, 1)));

        made.Codes.Should().Equal(said ? [PdfOperationCode.ImageRewritten] : []);
    }

    [Fact]
    public void A_code_past_a_strip_is_not_its_own()
    {
        var file = new TiffFile();
        var at = file.Put(0, 1);
        var bytes = file.Directory(Fields(file, Shorts(Compression, 3), Longs(StripOffsets, at), Longs(StripByteCounts, 1))).ToArray();

        using var made = ImagePage.Of(bytes);

        made["DecodeParms"].Should().NotContain("EndOfLine");
    }

    [Fact]
    public void A_jpeg_strip_cut_right_in_its_scan_is_taken()
    {
        var strip = ImageFiles.Jpeg(144, 72, 3);

        using var made = ImagePage.Of(One(strip, [.. Jpeg(6), Longs(StripByteCounts, Scan(strip) + 4)]));

        made.Image.GetRawBytes().Length.Should().Be(Scan(strip) + 4);
    }

    [Fact]
    public void A_profile_that_ends_with_the_file_is_used()
    {
        Field[] fields = [Shorts(Compression, 5), Shorts(Photometric, 2), Shorts(Samples, 3), Shorts(Bits, 8, 8, 8)];
        var profile = ImageFiles.Icc("RGB");
        byte[] file = [.. One([.. fields, Bytes(Icc, profile)]), .. profile];

        using var used = ImagePage.Of(Repointed(file, Icc, file.Length - profile.Length));
        used.Codes.Should().BeEmpty();

        using var past = ImagePage.Of(Repointed(file, Icc, file.Length - profile.Length + 1));
        past.Report.Entries.Should().ContainSingle().Which.Message.Should().Contain("past the end of the file");
    }

    [Fact]
    public void A_profile_shorter_than_its_header_is_not_used()
    {
        // The header goes on past what the field says, and says itself no longer.
        var profile = ImageFiles.Icc("RGB");
        BinaryPrimitives.WriteInt32BigEndian(profile, 90);
        var file = Counted(One(Shorts(Compression, 5), Shorts(Photometric, 2), Shorts(Samples, 3), Shorts(Bits, 8, 8, 8), Bytes(Icc, profile)), Icc, 100);

        using var made = ImagePage.Of(file);

        made.Codes.Should().Equal(PdfOperationCode.ImageColorProfileIgnored);
    }

    [Fact]
    public void A_field_of_no_known_type_is_passed_over()
    {
        var file = new TiffFile();

        using var made = ImagePage.Of(file.Directory([(Width, 99, [5]), .. Fields(file)]).ToArray());

        made["Width"].Should().Be("144");
    }

    [Theory]
    [InlineData(11, new long[] { 0x7F800000 })] // Infinity.
    [InlineData(11, new long[] { 0x7FC00000 })] // Not a number.
    [InlineData(5, new long[] { 144, 0 })]
    [InlineData(5, new long[0])]
    public void A_resolution_that_is_no_number_is_none(int type, long[] value)
    {
        // The other axis is then taken for both: 144 pixels at 144 to the inch.
        var file = new TiffFile();
        var fields = Fields(file, Without(XResolution));

        using var made = ImagePage.Of(file.Directory([(XResolution, type, value), .. fields]).ToArray());

        made.Page.MediaBox.Width.Should().BeApproximately(72, 0.001);
        made.Codes.Should().BeEmpty();
    }

    [Fact]
    public void A_file_of_smaller_copies_alone_is_its_first()
    {
        var file = new TiffFile();
        _ = file.Directory(Fields(file, [1], Longs(NewSubfileType, 1)));

        using var one = ImagePage.Of(file.ToArray());
        using var two = ImagePage.Of(file.Directory(Fields(file, [2], Longs(NewSubfileType, 1))).ToArray());

        one.Codes.Should().BeEmpty();
        two.Document.Pages.Count.Should().Be(1);
        two.Image.GetRawBytes().ToArray().Should().Equal(1);
        two.Report.Entries.Single().Message.Should().StartWith("1 frame ");
    }

    [Fact]
    public void Findings_are_reported_at_the_page_of_their_frame()
    {
        var file = new TiffFile();
        _ = file.Directory(Fields(file));
        _ = file.Directory(Fields(file, Without(XResolution), Without(YResolution), Bytes(Icc, 1, 2, 3, 4, 5)));

        using var made = ImagePage.Of(file.ToArray());

        made.Report.Entries.Select(entry => (entry.Code, (int)entry.PageIndex!)).Should().BeEquivalentTo(
            [(PdfOperationCode.ImageColorProfileIgnored, 1), (PdfOperationCode.ImageResolutionAssumed, 1)]);
    }

    [Fact]
    public void Inserting_a_file_inserts_a_page_for_each_frame()
    {
        var file = new TiffFile();
        _ = file.Directory(Fields(file, [1])).Directory(Fields(file, [2]));
        using var document = new PdfReader().Open(File.ReadAllBytes(Corpus.PathOf("documents/invoice/chromium-invoice-fr.pdf")));
        var pages = document.Pages.Count;

        document.Pages.InsertImage((PdfPageIndex)0, PdfImageSource.FromStream(() => new MemoryStream(file.ToArray())));

        document.Pages.Count.Should().Be(pages + 2);
        ImagePage.ImageOf(document.Pages[(PdfPageIndex)1]).GetRawBytes().ToArray().Should().Equal(2);
    }

    [Theory]
    [InlineData(2, 144, 72, false)]
    [InlineData(3, 144, 72 / 2.54, false)]
    [InlineData(1, 144, 108, true)] // No unit: the fallback, 96.
    [InlineData(9, 144, 108, true)]
    public void The_resolution_is_the_files_in_its_unit(int unit, int dots, double width, bool assumed)
    {
        using var made = ImagePage.Of(One(Fraction(XResolution, dots), Fraction(YResolution, dots), Shorts(ResolutionUnit, unit)), TrueSize);

        made.Page.MediaBox.Width.Should().BeApproximately(width, 0.001);
        made.Codes.Contains(PdfOperationCode.ImageResolutionAssumed).Should().Be(assumed);
    }

    [Fact]
    public void A_fax_keeps_the_shape_of_its_pixels()
    {
        using var fax = ImagePage.Of(One(Fraction(XResolution, 204), Fraction(YResolution, 102)), TrueSize);
        using var shape = ImagePage.Of(One(Fraction(XResolution, 2), Fraction(YResolution, 1), Shorts(ResolutionUnit, 1)), TrueSize);
        using var one = ImagePage.Of(One(Without(XResolution)), TrueSize);

        (fax.Page.MediaBox.Width / fax.Page.MediaBox.Height).Should().BeApproximately(1, 0.001);
        (shape.Page.MediaBox.Width / shape.Page.MediaBox.Height).Should().BeApproximately(1, 0.001);
        one.Page.MediaBox.Width.Should().Be(72);
    }

    [Theory]
    [InlineData(101, 1)]
    [InlineData(1, 101)]
    public void A_shape_no_pixel_has_is_a_square(int across, int down)
    {
        using var made = ImagePage.Of(One(Fraction(XResolution, across), Fraction(YResolution, down), Shorts(ResolutionUnit, 1)), TrueSize);

        made.Page.MediaBox.Should().Be(new PdfRectangle(0, 0, 108, 54));
    }

    [Fact]
    public void An_orientation_no_image_has_is_none()
    {
        using var made = ImagePage.Of(One(Shorts(Orientation, 9)));

        made.Matrix.Should().Equal(72, 0, 0, 36, 0, 0);
    }

    [Fact]
    public void A_single_strip_without_a_length_goes_to_the_end_of_the_file()
    {
        var file = new TiffFile();
        var fields = Fields(file, Without(StripByteCounts));
        fields = [.. fields.Select(field => field.Tag == StripOffsets ? Longs(StripOffsets, 200) : field)];
        _ = file.Directory(fields);
        _ = file.Put(new byte[200 - file.Length]);
        _ = file.Put(7, 8, 9);

        using var made = ImagePage.Of(file.ToArray());

        made.Image.GetRawBytes().ToArray().Should().Equal(7, 8, 9);
        made.Codes.Should().BeEmpty();
    }

    [Fact]
    public void Strips_cut_or_missing_leave_the_page_blank_there_and_are_said()
    {
        var file = new TiffFile();
        var at = file.Put(1, 2);
        _ = file.Directory(Fields(file, Shorts(RowsPerStrip, 12), Longs(StripOffsets, at, 100_000, 0, at + 1, 390), Shorts(StripByteCounts, 1, 9, 9, 0, 100)));
        _ = file.Put(new byte[400 - file.Length]);

        using var made = ImagePage.Of(file.ToArray());

        Images(made).Select(image => image.Data.Length / 2).Should().Equal(1, 10);
        ImagePage.Content(made.Page).Should().Be("q 72 0 0 6 0 30 cm /Im0 Do Q\nq 72 0 0 6 0 6 cm /Im1 Do Q");
        made.Codes.Should().Equal(PdfOperationCode.ImageDataTruncated);

        // Three with nothing, one cut, and the sixth its frame does not name.
        made.Report.Entries[0].Message.Should().Contain("5 strips");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_chain_that_comes_back_or_leaves_the_file_ends_there_and_is_said(bool cycle)
    {
        var file = new TiffFile();
        _ = file.Directory(Fields(file, [1]));
        var first = file.Last;
        _ = file.Directory(Fields(file, [2])).Link(cycle ? first : file.Length + 5000);
        _ = file.Put(new byte[2000]); // Room for the frames to be read twice over.

        using var made = ImagePage.Of(file.ToArray());

        made.Document.Pages.Count.Should().Be(2);
        made.Report.Entries.Select(entry => (entry.Code, (int)entry.PageIndex!)).Should().Equal((PdfOperationCode.ImageDataTruncated, 0));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    [InlineData(2, 0)]
    public void A_damaged_frame_is_left_out_and_said_and_the_others_are_pages(int damaged, int first)
    {
        var file = new TiffFile();

        for (var i = 0; i < 3; i++)
        {
            // Its profile is one that is not used: what was to be said of a frame goes with it.
            _ = file.Directory(Fields(file, [(byte)i, 9], [.. i == damaged ? (Field[])[Without(Width), Bytes(Icc, 1, 2, 3, 4, 5)] : []]));
        }

        using var made = ImagePage.Of(file.ToArray());

        made.Document.Pages.Select(page => (int)ImagePage.ImageOf(page).GetRawBytes().Span[0]).Should().HaveCount(2).And.StartWith(first).And.NotContain(damaged);
        made.Report.Entries.Select(entry => (entry.Code, (int)entry.PageIndex!)).Should().Equal((PdfOperationCode.ImageDataTruncated, 0));
        made.Report.Entries[0].Message.Should().Contain("1 frame ").And.Contain("no size");
    }

    [Fact]
    public void A_frame_whose_strips_do_not_read_says_nothing_of_its_own()
    {
        var file = new TiffFile();
        _ = file.Directory(Fields(file)).Directory(Fields(file, Longs(StripOffsets, 5000), Bytes(Icc, 1, 2, 3, 4, 5))).Directory(Fields(file, Longs(StripOffsets, 6000)));

        using var made = ImagePage.Of(file.ToArray());

        made.Document.Pages.Should().ContainSingle();
        made.Codes.Should().Equal(PdfOperationCode.ImageDataTruncated);
        made.Report.Entries[0].Message.Should().Contain("2 frames");
    }

    [Fact]
    public void A_frame_pdf_cannot_hold_refuses_the_file_and_is_named()
    {
        var file = new TiffFile();
        _ = file.Directory(Fields(file)).Directory(Fields(file, Without(Width))).Directory(Fields(file, Shorts(NewSubfileType, 1)))
            .Directory(Fields(file, Shorts(Compression, 50000)));

        FluentActions.Invoking(() => ImagePage.Of(file.ToArray())).Should().Throw<PdfImageException>().WithMessage("*compression 50000*frame 4 of the file*")
            .Which.Fault.Should().Be(PdfImageFault.Unsupported);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void A_last_directory_cut_before_its_link_is_a_page_and_the_cut_is_said(int cut)
    {
        var file = new TiffFile();
        var bytes = file.Directory(Fields(file)).Directory(Fields(file)).ToArray();

        using var made = ImagePage.Of(bytes[..^cut]);

        made.Document.Pages.Count.Should().Be(2);
        made.Report.Entries.Select(entry => (entry.Code, (int)entry.PageIndex!)).Should().Equal((PdfOperationCode.ImageDataTruncated, 0));
    }

    [Fact]
    public void Strips_past_the_rows_of_their_frame_are_left_out_and_said()
    {
        using var made = ImagePage.Of(One(Longs(StripOffsets, 8, 9, 10), Longs(StripByteCounts, 2, 1, 1)));

        Images(made).Should().ContainSingle().Which.Data.Should().Be("26A1");
        made.Codes.Should().Equal(PdfOperationCode.ImageDataTruncated);
        made.Report.Entries[0].Message.Should().Contain("2 strips");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_strip_without_a_length_ends_where_the_next_directory_starts(bool dataFirst)
    {
        // Each frame's data before its directory, or both before the first.
        var file = new TiffFile();
        var (one, two) = (file.Put(1, 2), dataFirst ? file.Put(3, 4) : 0);
        _ = file.Directory(Fields(file, [], Longs(StripOffsets, one), Without(StripByteCounts)));
        var first = Directories(file.ToArray()).Single();
        two = dataFirst ? two : file.Put(3, 4);
        _ = file.Directory(Fields(file, [], Longs(StripOffsets, two), Longs(StripByteCounts, 0)));
        var bytes = file.ToArray();
        var second = Directories(bytes)[1];

        using var made = ImagePage.Of(bytes);

        var strips = made.Document.Pages.Select(page => ImagePage.ImageOf(page).GetRawBytes().ToArray()).ToArray();
        strips.Should().HaveCount(2);
        int[] directories = [first, second];
        strips[0].Should().Equal(bytes[one..directories.Where(at => at > one).Min()]);
        strips[1].Should().Equal(bytes[two..directories.Where(at => at > two).Append(bytes.Length).Min()]);
        made.Codes.Should().BeEmpty();
    }

    [Fact]
    public void A_jpeg_strip_that_does_not_read_is_missing_and_said()
    {
        var file = new TiffFile();
        var strip = ImageFiles.Jpeg(144, 24, 3);
        var (sound, broken) = (file.Put(strip), file.Put([.. new byte[4], .. strip[4..]]));
        _ = file.Directory(Fields(file, [.. Jpeg(6), Shorts(RowsPerStrip, 24), Longs(StripOffsets, sound, broken, broken), Longs(StripByteCounts, strip.Length, strip.Length, strip.Length)]));

        using var made = ImagePage.Of(file.ToArray());

        Images(made).Should().ContainSingle();
        made.Codes.Should().Equal(PdfOperationCode.ImageDataTruncated);
        made.Report.Entries[0].Message.Should().Contain("2 strips");
    }

    [Theory]
    [InlineData(0x11, "<</ColorTransform 0>>")]
    [InlineData(0x22, null)] // Fewer samples of the second color than of the first: chrominances, whatever the frame says.
    public void A_jpeg_of_chrominances_a_frame_calls_red_green_and_blue_is_read_as_what_it_is(int sampling, string? parameters)
    {
        var strip = ImageFiles.Jpeg(144, 72, 3);
        var frame = strip.AsSpan().IndexOf([(byte)0xFF, (byte)0xC0]);
        strip[frame + 11] = (byte)sampling;

        using var made = ImagePage.Of(One(strip, Jpeg(2)));

        Images(made)[0].Parameters.Should().Be(parameters);
    }

    [Fact]
    public void Frames_of_the_same_strip_and_palette_write_each_once()
    {
        var file = new TiffFile();
        var at = file.Put(Data);
        Field[] fields = [Shorts(Compression, 5), Shorts(Photometric, 3), Shorts(Bits, 1), Shorts(ColorMap, 0, 65535, 0, 65535, 0, 65535), Longs(StripOffsets, at)];
        _ = file.Directory(Fields(file, fields)).Directory(Fields(file, [.. fields, Fraction(XResolution, 72)]));

        using var made = Open(file.ToArray(), 100).Document;

        // The catalog, the pages, the palette, the image, and two objects a page.
        ImagePage.Written(made.Trailer.GetRaw(PdfName.Get("Size"))).Should().Be("9");
    }

    [Fact]
    public void What_the_pages_repeat_of_the_file_is_held_to_the_guard()
    {
        // One strip of 100 KB, which each frame reads at a width of its own: its bytes again, and its piece.
        var file = new TiffFile();
        var at = file.Put(new byte[100 * 1024]);

        for (var i = 0; i < 10; i++)
        {
            _ = file.Directory(Fields(file, Shorts(Width, 100 + i), Longs(StripOffsets, at), Longs(StripByteCounts, 100 * 1024)));
        }

        var bytes = file.ToArray();

        FluentActions.Invoking(() => Open(bytes, (10 * 9) + (9 * 101) - 1)).Should().Throw<PdfLimitExceededException>();
        Open(bytes, (10 * 9) + (9 * 101)).Document.Dispose();
    }

    [Fact]
    public void The_tables_strips_share_are_held_to_the_guard()
    {
        byte[] tables = [0xFF, 0xD8, .. ImageFiles.Segment(0xDB, new byte[2042]), 0xFF, 0xD9]; // 2 KB without the last marker.
        var strip = ImageFiles.Jpeg(144, 8, 3);
        var file = new TiffFile();
        var at = Enumerable.Range(0, 9).Select(_ => (long)file.Put(strip)).ToArray();
        _ = file.Directory(Fields(file, [.. Jpeg(6, tables), Shorts(RowsPerStrip, 8), Longs(StripOffsets, at), Longs(StripByteCounts, [.. at.Select(_ => (long)strip.Length)])]));
        var bytes = file.ToArray();

        // Eight for the page, and for each strip its two pieces and two of tables.
        FluentActions.Invoking(() => Open(bytes, 8 + (9 * 4) - 1)).Should().Throw<PdfLimitExceededException>();
        Open(bytes, 8 + (9 * 4)).Document.Dispose();
    }

    [Fact]
    public void The_pieces_of_every_strip_are_counted_together()
    {
        // Two strips of 50 runs, each followed by a byte that does nothing.
        byte[] runs = [.. Enumerable.Range(0, 50).SelectMany(_ => (byte[])[0, 7, 128])];
        var file = new TiffFile();
        var (one, two) = (file.Put(runs), file.Put(runs));
        _ = file.Directory(Fields(file, Shorts(Compression, 32773), Shorts(RowsPerStrip, 36), Longs(StripOffsets, one, two), Longs(StripByteCounts, runs.Length, runs.Length)));
        var bytes = file.ToArray();

        FluentActions.Invoking(() => Open(bytes, 8 + (2 * 51) - 1)).Should().Throw<PdfLimitExceededException>();
        Open(bytes, 8 + (2 * 51)).Document.Dispose();
    }

    [Theory]
    [InlineData(3, 144, false)]
    [InlineData(4, 144, false)]
    [InlineData(11, 0x43100000, false)] // 144 as a floating-point number.
    [InlineData(11, 0x7F800000, true)] // Infinity.
    [InlineData(2, 144, true)] // Text.
    public void A_resolution_of_another_type_is_read(int type, long value, bool assumed)
    {
        using var made = ImagePage.Of(One((XResolution, type, [value]), (YResolution, type, [value])));

        made.Codes.Contains(PdfOperationCode.ImageResolutionAssumed).Should().Be(assumed);
        made.Page.MediaBox.Width.Should().Be(assumed ? 108 : 72);
    }

    [Theory]
    [InlineData(8)]
    [InlineData(9)]
    public void A_size_written_as_a_signed_number_is_read(int type)
    {
        using var made = ImagePage.Of(One((Width, type, [144])));

        made.Page.MediaBox.Width.Should().Be(72);
        FluentActions.Invoking(() => ImagePage.Of(One((Width, 9, [-144])))).Should().Throw<PdfImageException>();
    }

    [Fact]
    public void Writing_the_pages_can_be_canceled()
    {
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();

        FluentActions.Invoking(() => ImageDocument.Open(PdfImageSource.FromStream(() => new MemoryStream(One())), PdfImagePageOptions.Default, PdfReaderLimits.Default, canceled.Token))
            .Should().Throw<OperationCanceledException>();
    }

    public static TheoryData<string, PdfImageFault, string> Refusals => new()
    {
        { "bigtiff", PdfImageFault.Unsupported, "BigTIFF" },
        { "header", PdfImageFault.Damaged, "before its first directory" },
        { "no directory", PdfImageFault.Damaged, "no directory" },
        { "directory in the header", PdfImageFault.Damaged, "no directory" },
        { "directory cut", PdfImageFault.Damaged, "no directory" },
        { "no width", PdfImageFault.Damaged, "no size" },
        { "height too large", PdfImageFault.Damaged, "no size" },
        { "no strips", PdfImageFault.Damaged, "where its data is" },
        { "strip past the end", PdfImageFault.Damaged, "not in the file" },
        { "tiles of no size", PdfImageFault.Damaged, "tiles no size" },
        { "uneven bits", PdfImageFault.Unsupported, "width" },
        { "12 bits", PdfImageFault.Unsupported, "width" },
        { "transparency", PdfImageFault.Unsupported, "beside its colors" },
        { "too few samples", PdfImageFault.Damaged, "fewer samples" },
        { "planes", PdfImageFault.Unsupported, "apart" },
        { "floating point", PdfImageFault.Unsupported, "floating-point" },
        { "other inks", PdfImageFault.Unsupported, "inks" },
        { "lab", PdfImageFault.Unsupported, "photometric interpretation 8" },
        { "ycbcr", PdfImageFault.Unsupported, "outside a JPEG" },
        { "palette missing", PdfImageFault.Damaged, "palette" },
        { "palette of 16 bits", PdfImageFault.Unsupported, "256 colors" },
        { "fax of 8 bits", PdfImageFault.Unsupported, "fax" },
        { "fax with a palette", PdfImageFault.Unsupported, "fax" },
        { "predictor 3", PdfImageFault.Unsupported, "predictor" },
        { "old lzw", PdfImageFault.Unsupported, "TIFF 5.0" },
        { "old jpeg", PdfImageFault.Unsupported, "TIFF 6.0" },
        { "zstd", PdfImageFault.Unsupported, "compression 50000" },
        { "jpeg of 1 bit", PdfImageFault.Unsupported, "8 bits a color" },
        { "jpeg that is none", PdfImageFault.Damaged, "does not read" },
        { "jpeg without a scan", PdfImageFault.Damaged, "does not read" },
        { "jpeg without a size", PdfImageFault.Damaged, "does not read" },
        { "jpeg of zero rows", PdfImageFault.Damaged, "does not read" },
        { "jpeg of other colors", PdfImageFault.Damaged, "does not read" },
        { "jpeg segment past the end", PdfImageFault.Damaged, "does not read" },
        { "lossless jpeg", PdfImageFault.Unsupported, "neither baseline" },
        { "tables that are none", PdfImageFault.Damaged, "tables" },
        { "tables too long", PdfImageFault.Damaged, "tables" },
        { "no height", PdfImageFault.Damaged, "no size" },
        { "a width that is a fraction", PdfImageFault.Damaged, "no size" },
        { "palette past the end", PdfImageFault.Damaged, "palette" },
        { "jpeg of a palette", PdfImageFault.Unsupported, "8 bits a color" },
        { "tables too short", PdfImageFault.Damaged, "tables" },
        { "tables past the end", PdfImageFault.Damaged, "tables" },
        { "tables by the billion", PdfImageFault.Damaged, "tables" },
        { "tiles of no width", PdfImageFault.Damaged, "tiles no size" },
        { "tiles too wide", PdfImageFault.Damaged, "tiles no size" },
        { "tiles of no height", PdfImageFault.Damaged, "tiles no size" },
        { "jpeg without a start", PdfImageFault.Damaged, "does not read" },
        { "jpeg with a stray byte", PdfImageFault.Damaged, "does not read" },
        { "jpeg segment of no length", PdfImageFault.Damaged, "does not read" },
        { "jpeg frame cut short", PdfImageFault.Damaged, "does not read" },
        { "jpeg of zero columns", PdfImageFault.Damaged, "does not read" },
        { "jpeg of 12 bits", PdfImageFault.Unsupported, "neither baseline" },
        { "jpeg whose scan is past its strip", PdfImageFault.Damaged, "does not read" },
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public void A_file_pdf_cannot_hold_or_that_does_not_read_is_refused(string shape, PdfImageFault fault, string says)
    {
        var strip = ImageFiles.Jpeg(144, 72, 3);

        var file = shape switch
        {
            "bigtiff" => [(byte)'I', (byte)'I', 43, 0, 8, 0, 0, 0, 16, 0, 0, 0, 0, 0, 0, 0],
            "header" => [(byte)'I', (byte)'I', 42, 0, 8, 0],
            "no directory" => new TiffFile().Link(500).ToArray(),
            "directory in the header" => Linked(6),
            "directory cut" => One()[..^5],
            "no width" => One(Without(Width)),
            "height too large" => One(Longs(Height, 0x80000000)),
            "no strips" => One(Without(StripOffsets)),
            "strip past the end" => One(Longs(StripOffsets, 5000)),
            "tiles of no size" => One(Longs(TileOffsets, 8), Longs(TileByteCounts, 1), Shorts(TileWidth, 16)),
            "uneven bits" => One(Shorts(Compression, 5), Shorts(Photometric, 2), Shorts(Samples, 3), Shorts(Bits, 8, 8, 4)),
            "12 bits" => One(Shorts(Compression, 5), Shorts(Bits, 12)),
            "transparency" => One(Shorts(Compression, 5), Shorts(Photometric, 2), Shorts(Samples, 4), Shorts(Bits, 8, 8, 8, 8)),
            "too few samples" => One(Shorts(Compression, 5), Shorts(Photometric, 2), Shorts(Bits, 8)),
            "planes" => One(Shorts(Compression, 5), Shorts(Photometric, 2), Shorts(Samples, 3), Shorts(Bits, 8, 8, 8), Shorts(Planar, 2)),
            "floating point" => One(Shorts(Compression, 5), Shorts(Bits, 16), Shorts(SampleFormat, 3)),
            "other inks" => One(Shorts(Compression, 5), Shorts(Photometric, 5), Shorts(Samples, 4), Shorts(Bits, 8, 8, 8, 8), Shorts(InkSet, 2)),
            "lab" => One(Shorts(Photometric, 8)),
            "ycbcr" => One(Shorts(Compression, 5), Shorts(Photometric, 6), Shorts(Samples, 3), Shorts(Bits, 8, 8, 8)),
            "palette missing" => One(Shorts(Compression, 5), Shorts(Photometric, 3), Shorts(Bits, 4), Shorts(ColorMap, new long[47])),
            "palette of 16 bits" => One(Shorts(Compression, 5), Shorts(Photometric, 3), Shorts(Bits, 16)),
            "fax of 8 bits" => One(Shorts(Bits, 8)),
            "fax with a palette" => One(Shorts(Photometric, 3), Shorts(ColorMap, 1, 2, 3, 4, 5, 6)),
            "predictor 3" => One(Shorts(Compression, 8), Shorts(Bits, 8), Shorts(Predictor, 3)),
            "old lzw" => One([0, 1, 2], Shorts(Compression, 5), Shorts(Bits, 8)),
            "old jpeg" => One(strip, [.. Jpeg(6), Shorts(Compression, 6)]),
            "zstd" => One(Shorts(Compression, 50000), Shorts(Bits, 8)),
            "jpeg of 1 bit" => One(strip, Shorts(Compression, 7)),
            "jpeg that is none" => One(Data, Jpeg(6)),
            "jpeg without a scan" => One([0xFF, 0xD8, .. ImageFiles.Frame(144, 72, 3), 0xFF, 0xD9], Jpeg(6)),
            "jpeg without a size" => One([0xFF, 0xD8, .. ImageFiles.Segment(0xDA, 1, 2, 3)], Jpeg(6)),
            "jpeg of zero rows" => One(ImageFiles.Jpeg(144, 0, 3), Jpeg(6)),
            "jpeg of other colors" => One(ImageFiles.Jpeg(144, 72, 1), Jpeg(6)),
            "jpeg segment past the end" => One([0xFF, 0xD8, 0xFF, 0xDB, 0x70, 0, 1, 2, 3], Jpeg(6)),
            "lossless jpeg" => One(ImageFiles.JpegOf(ImageFiles.Frame(144, 72, 3, 0xC3)), Jpeg(6)),
            "tables that are none" => One(strip, Jpeg(6, [1, 2, 3, 4, 5])),
            "tables too long" => One(strip, Jpeg(6, [0xFF, 0xD8, .. new byte[70_000]])),
            "no height" => One(Longs(Height, 0)),
            "a width that is a fraction" => One((Width, 5, [144, 1])),
            "palette past the end" => One(Shorts(Compression, 5), Shorts(Photometric, 3), Shorts(Bits, 4), Shorts(ColorMap, new long[48])) is var bytes ? Repointed(bytes, ColorMap, bytes.Length - 95) : [],
            "jpeg of a palette" => One(strip, Shorts(Compression, 7), Shorts(Photometric, 3), Shorts(Bits, 8), Shorts(ColorMap, new long[768])),
            "tables too short" => One(strip, Jpeg(6, [0xFF, 0xD8, 0xFF])),
            "tables past the end" => Counted(One(strip, Jpeg(6, [0xFF, 0xD8, 0, 0, 0, 0])), JpegTables, 5000),
            "tables by the billion" => Counted(One(strip, [.. Jpeg(6), Shorts(JpegTables, 0xFFD8, 0xFFD8, 0xFFD8)]), JpegTables, 0x80000003), // Six bytes, but for the four billion.
            "tiles of no width" => One(Longs(TileOffsets, 8), Longs(TileByteCounts, 1), Shorts(TileWidth, 0), Shorts(TileLength, 16)),
            "tiles too wide" => One(Longs(TileOffsets, 8), Longs(TileByteCounts, 1), Longs(TileWidth, 0x80000000), Shorts(TileLength, 16)),
            "tiles of no height" => One(Longs(TileOffsets, 8), Longs(TileByteCounts, 1), Shorts(TileWidth, 16), Shorts(TileLength, 0)),
            "jpeg without a start" => One([0, 0, .. strip[2..]], Jpeg(6)),
            "jpeg with a stray byte" => One([0xFF, 0xD8, 0, .. strip[3..]], Jpeg(6)),
            "jpeg segment of no length" => One([0xFF, 0xD8, 0xFF, 0xE0, 0, 0, .. strip[2..]], Jpeg(6)),
            "jpeg frame cut short" => One([0xFF, 0xD8, 0xFF, 0xC0, 0, 8, 8, 0, 72, 0, 144, 3, .. ImageFiles.Segment(0xDA, 1, 2, 3, 4, 5, 6)], Jpeg(6)),
            "jpeg of zero columns" => One(ImageFiles.Jpeg(0, 72, 3), Jpeg(6)),
            "jpeg of 12 bits" => One(ImageFiles.JpegOf(ImageFiles.Frame(144, 72, 3, 0xC1, bits: 12)), Jpeg(6)),
            "jpeg whose scan is past its strip" => One(strip, [.. Jpeg(6), Longs(StripByteCounts, Scan(strip) + 3)]),
            _ => throw new ArgumentOutOfRangeException(nameof(shape)),
        };

        var refused = FluentActions.Invoking(() => ImagePage.Of(file)).Should().Throw<PdfImageException>().Which;

        refused.Fault.Should().Be(fault);
        refused.Message.Should().Contain(says);

        static byte[] Linked(int offset)
        {
            var file = new TiffFile();
            return file.Directory(Fields(file)) is not null && file.ToArray() is var bytes ? [.. bytes[..7], (byte)offset, .. bytes[8..]] : [];
        }
    }

    [Fact]
    public void A_million_frames_cost_no_more_than_the_guard_lets_them()
    {
        var file = new TiffFile();
        var at = file.Put(Data);
        var fields = Fields(file, Longs(StripOffsets, at));

        for (var i = 0; i < 40; i++)
        {
            _ = file.Directory(fields);
        }

        var bytes = file.ToArray();

        // Nine pieces a frame: its strip, and eight for its page.
        FluentActions.Invoking(() => Open(bytes, (40 * 9) - 1)).Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCode.LimitImagePieces);
        using var made = Open(bytes, 40 * 9).Document;
        made.Pages.Count.Should().Be(40);
    }

    [Fact]
    public void Strips_claimed_by_the_billion_allocate_nothing()
    {
        var file = One(Longs(Width, 9), Longs(Height, int.MaxValue - 100), Longs(RowsPerStrip, 1), (StripOffsets, 4, [1]));
        var claimed = Counted(file, StripOffsets, 0x7FFFFFFF);

        FluentActions.Invoking(() => Open(claimed, 1000)).Should().Throw<PdfLimitExceededException>();
        FluentActions.Invoking(() => Open(claimed, int.MaxValue)).Should().Throw<PdfImageException>();
    }

    /// <summary>Gives where the scan of <paramref name="jpeg"/> starts.</summary>
    private static int Scan(byte[] jpeg) => jpeg.AsSpan().IndexOf((ReadOnlySpan<byte>)[0xFF, 0xDA]);

    /// <summary>Gives <paramref name="file"/>, big-endian, with <paramref name="tag"/> said to have <paramref name="count"/> values.</summary>
    private static byte[] Counted(byte[] file, int tag, uint count)
    {
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(Field(file, tag) + 4), count);
        return file;
    }

    /// <summary>Gives <paramref name="file"/>, big-endian, with the values of <paramref name="tag"/> said to be at <paramref name="offset"/>.</summary>
    private static byte[] Repointed(byte[] file, int tag, int offset)
    {
        BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(Field(file, tag) + 8), offset);
        return file;
    }

    /// <summary>Gives where <paramref name="tag"/> is in the first directory of <paramref name="file"/>, big-endian.</summary>
    private static int Field(byte[] file, int tag)
    {
        var at = (int)BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(4)) + 2;

        while (BinaryPrimitives.ReadUInt16BigEndian(file.AsSpan(at)) != tag)
        {
            at += 12;
        }

        return at;
    }

    [Theory]
    [InlineData(0, "5 frames")]
    [InlineData(-1, "4 frames")]
    public void Directories_that_lie_over_one_another_end_the_walk(int more, string read)
    {
        // A sound frame, then 200 directories of which each claims the 60 entries after it, the next among them: 146 KB in all, of a
        // file as long as the first and five of them.
        var file = new TiffFile();
        _ = file.Directory(Fields(file));
        var first = file.Length;
        _ = file.Link(first);
        var bytes = file.ToArray().Concat(new byte[(200 * 16) + 800]).ToArray();
        var length = 2 + (8 * 12) + 4 + (5 * (2 + (60 * 12) + 4)) + more;

        for (var i = 0; i < 200; i++)
        {
            var at = first + (i * 16);
            bytes[at + 1] = 60;
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(at + 2 + (60 * 12)), (uint)at + 16);
        }

        using var made = ImagePage.Of(bytes[..length]);

        made.Report.Entries.Select(entry => entry.Message).Should().Contain(message => message.Contains("the next directory is not in the file whole", StringComparison.Ordinal))
            .And.Contain(message => message.StartsWith(read, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0, 10, true)]
    [InlineData(0, 9, false)]
    [InlineData(1023, 10, true)]
    [InlineData(1024, 10, false)]
    [InlineData(1024, 11, true)]
    public void What_strips_take_past_the_length_of_the_file_is_counted_as_the_file_repeated(int more, int pieces, bool taken)
    {
        var file = new TiffFile();
        var data = file.Put(new byte[4000]);

        // The two take the whole of the file, and as many bytes more as asked: eight pieces for the frame, one for each.
        _ = file.Directory(Fields(file, Shorts(RowsPerStrip, 36), Longs(StripOffsets, data, data + 1), Longs(StripByteCounts, 0x1111, 0x1111)));
        var bytes = file.ToArray();
        var at = bytes.AsSpan().IndexOf([(byte)0, (byte)0, (byte)0x11, (byte)0x11, (byte)0, (byte)0, (byte)0x11, (byte)0x11]);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(at), bytes.Length / 2);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(at + 4), bytes.Length - (bytes.Length / 2) + more);

        var open = FluentActions.Invoking(() => Open(bytes, pieces).Document.Dispose());

        if (taken)
        {
            open.Should().NotThrow();
        }
        else
        {
            open.Should().Throw<PdfLimitExceededException>().Which.Message.Should().Contain("MaxImagePieces");
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(100)]
    public void Data_made_as_it_is_read_counts_the_stretches_it_is_made_from_for_each_page_that_repeats_it(int runs)
    {
        // PackBits of reversed bits, a run of one byte and a byte that says nothing, over and over: two frames of two heights.
        var file = new TiffFile();
        var data = file.Put([.. Enumerable.Repeat<byte[]>([0, 0x55, 1], runs).SelectMany(run => run)]);

        foreach (var height in (int[])[36, 37])
        {
            _ = file.Directory(Fields(file, Shorts(Height, height), Shorts(RowsPerStrip, height), Shorts(Compression, 32773), Shorts(266, 2), Longs(StripOffsets, data), Longs(StripByteCounts, runs * 3)));
        }

        var bytes = file.ToArray();

        // Eight pieces for each frame, three for the data, and each stretch twice.
        Open(bytes, 19 + (2 * runs)).Document.Dispose();
        FluentActions.Invoking(() => Open(bytes, 18 + (2 * runs))).Should().Throw<PdfLimitExceededException>();
    }

    [Fact]
    public void A_strip_said_longer_than_it_is_costs_no_other_frame()
    {
        var file = new TiffFile();
        var strips = Enumerable.Range(1, 3).Select(value => Enumerable.Repeat((byte)value, 1000).ToArray()).ToArray();
        _ = file.Directory(Fields(file, strips[0], Longs(StripByteCounts, uint.MaxValue)));
        _ = file.Directory(Fields(file, strips[1])).Directory(Fields(file, strips[2]));

        using var made = ImagePage.Of(file.ToArray());

        made.Document.Pages.Select(page => ImagePage.ImageOf(page).GetRawBytes().ToArray()).Skip(1).Should().BeEquivalentTo(strips[1..], options => options.WithStrictOrdering());
        ImagePage.ImageOf(made.Document.Pages[(PdfPageIndex)0]).GetRawBytes().ToArray().Should().StartWith(strips[0]);
        made.Report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.ImageDataTruncated);
    }

    [Fact]
    public void A_directory_of_zeros_ends_the_frames_and_says_so()
    {
        var file = new TiffFile();
        _ = file.Directory(Fields(file)).Link(file.Length);
        var bytes = (byte[])[.. file.ToArray(), .. new byte[100]];

        using var made = ImagePage.Of(bytes);

        made.Document.Pages.Count.Should().Be(1);
        made.Report.Entries.Should().ContainSingle().Which.Message.Should().Contain("any after is lost");
    }

    [Theory]
    [InlineData(1, "frame 1 of the file")]
    [InlineData(2, "frame 2 of the file")]
    public void A_frame_that_does_not_read_is_named(int damaged, string named)
    {
        var file = new TiffFile();

        for (var frame = 1; frame <= 3; frame++)
        {
            _ = file.Directory(Fields(file, frame == damaged ? [Shorts(Width, 0)] : (Field[])[]));
        }

        using var made = ImagePage.Of(file.ToArray());

        made.Document.Pages.Count.Should().Be(2);
        made.Report.Entries.Should().ContainSingle().Which.Message.Should().Contain(named);
    }

    [Fact]
    public void The_first_frame_of_several_is_named_where_it_is_the_one_refused()
    {
        var file = new TiffFile();
        _ = file.Directory(Fields(file, Shorts(Compression, 6))).Directory(Fields(file));

        FluentActions.Invoking(() => ImagePage.Of(file.ToArray())).Should().Throw<PdfImageException>().WithMessage("*It is frame 1 of the file*");
    }

    [Fact]
    public void Data_in_pieces_written_again_costs_as_many_pieces_again()
    {
        // 100 runs each with a byte that does nothing after it: 100 pieces, and the last byte written. Two frames of other widths name them.
        var file = new TiffFile();
        var at = file.Put([.. Enumerable.Repeat((byte[])[0, 0x61, 0x80], 100).SelectMany(run => run)]);
        Field[] fields = [Shorts(Compression, 32773), Shorts(Bits, 8), Shorts(Photometric, 1), Longs(StripOffsets, at), Longs(StripByteCounts, 300)];
        _ = file.Directory(Fields(file, fields)).Directory(Fields(file, [.. fields, Shorts(Width, 145)]));
        var bytes = file.ToArray();

        // A frame's eight and its strip, twice; the 100 past the strip's own; and the 101 written again.
        FluentActions.Invoking(() => Open(bytes, 218).Document.Dispose()).Should().Throw<PdfLimitExceededException>();
        FluentActions.Invoking(() => Open(bytes, 219).Document.Dispose()).Should().NotThrow();
    }

    [Fact]
    public void A_profile_counts_among_what_lies_over_one_another()
    {
        var file = new TiffFile();
        var profile = (byte[])[.. ImageFiles.Icc("RGB"), .. new byte[2000]];
        var fields = Fields(file, Shorts(Compression, 5), Shorts(Photometric, 2), Shorts(Samples, 3), Shorts(Bits, 8, 8, 8), Longs(StripOffsets, 8), Longs(StripByteCounts, 9000), Bytes(Icc, profile));
        var bytes = file.Directory(fields).ToArray();

        // The strip goes to the end of the file, over the profile, whose bytes past the length of the file are two pieces.
        FluentActions.Invoking(() => Open(bytes, 11).Document.Dispose()).Should().Throw<PdfLimitExceededException>();
        FluentActions.Invoking(() => Open(bytes, 12).Document.Dispose()).Should().NotThrow();
    }

    [Fact]
    public void Frames_that_name_the_same_profile_share_it()
    {
        var file = new TiffFile();
        byte[] profile = [.. ImageFiles.Icc("RGB"), .. new byte[4000]];
        var at = file.Put(profile);
        Field[] fields = [Shorts(Compression, 5), Shorts(Photometric, 2), Shorts(Samples, 3), Shorts(Bits, 8, 8, 8), (Icc, 7, [.. profile.Select(value => (long)value)])];
        _ = file.Directory(Fields(file, fields)).Directory(Fields(file, fields));
        var bytes = file.ToArray();

        // Both directories are made to name the first copy.
        for (var i = 0; i + 12 <= bytes.Length; i++)
        {
            if (bytes.AsSpan(i, 4).SequenceEqual((byte[])[0x87, 0x73, 0, 7]))
            {
                BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(i + 8), at);
            }
        }

        using var made = Open(bytes, 100).Document;

        // The catalog, the pages, the profile, and three objects a page.
        ImagePage.Written(made.Trailer.GetRaw(PdfName.Get("Size"))).Should().Be("10");
    }

    [Theory]
    [InlineData(65_536, false)]
    [InlineData(65_537, true)]
    public void Tables_past_what_any_decoder_keeps_are_damage(int length, bool refused)
    {
        byte[] tables = [0xFF, 0xD8, .. new byte[length - 2]];
        var open = FluentActions.Invoking(() => Open(One(ImageFiles.Jpeg(144, 72, 3), Jpeg(6, tables)), 1000).Document.Dispose());

        if (refused)
        {
            open.Should().Throw<PdfImageException>().WithMessage("*tables*");
        }
        else
        {
            open.Should().NotThrow();
        }
    }

    [Fact]
    public void A_strip_two_frames_give_other_tables_or_colors_is_not_shared()
    {
        var file = new TiffFile();
        var strip = ImageFiles.Jpeg(144, 72, 3);
        var at = file.Put(strip);
        Field[] place = [Longs(StripOffsets, at), Longs(StripByteCounts, strip.Length)];
        byte[] one = [0xFF, 0xD8, .. ImageFiles.Segment(0xDB, 1), 0xFF, 0xD9];
        byte[] two = [0xFF, 0xD8, .. ImageFiles.Segment(0xDB, 2, 2), 0xFF, 0xD9];
        _ = file.Directory(Fields(file, [.. Jpeg(6, one), .. place])).Directory(Fields(file, [.. Jpeg(6, two), .. place]))
            .Directory(Fields(file, [Shorts(Compression, 7), Shorts(Photometric, 1), Shorts(Bits, 8), .. place]));

        using var made = ImagePage.Of(file.ToArray());

        made.Document.Pages.Select(page => ImagePage.ImageOf(page).GetRawBytes().Length - strip.Length).Should().Equal(5, 6);
        made.Report.Entries.Should().Contain(entry => entry.Code == PdfOperationCode.ImageDataTruncated); // The gray frame, whose strip has three colors.
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Data_written_otherwise_is_said_or_refused(bool jpeg)
    {
        var file = jpeg
            ? One(ImageFiles.Jpeg(144, 72, 3), Jpeg(6, [0xFF, 0xD8, .. ImageFiles.Segment(0xDB, 1), 0xFF, 0xD9]))
            : One([1, 7, 8, 128, 0, 9], Shorts(Compression, 32773));

        using var made = ImagePage.Of(file);

        made.Codes.Should().Equal(PdfOperationCode.ImageRewritten);
        FluentActions.Invoking(() => ImagePage.Of(file, new PdfImagePageOptions { AllowLosslessRewrites = false })).Should().Throw<PdfImageException>()
            .WithMessage("*AllowLosslessRewrites*").Which.Fault.Should().Be(PdfImageFault.RewriteRefused);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Data_the_page_holds_as_it_is_needs_no_rewrite(bool jpeg)
    {
        using var made = ImagePage.Of(
            jpeg ? One(ImageFiles.Jpeg(144, 72, 3), Jpeg(6)) : One([1, 7, 8, 0, 9], Shorts(Compression, 32773)), new PdfImagePageOptions { AllowLosslessRewrites = false });

        made.Codes.Should().BeEmpty();
    }

    [Fact]
    public void What_is_said_of_the_file_is_told_at_the_first_page_taken_and_what_is_said_of_a_frame_at_its_own()
    {
        var file = new TiffFile();
        var strip = ImageFiles.Jpeg(144, 72, 3, ImageFiles.Segment(0xFE, 1, 2, 3));
        _ = file.Directory(Fields(file)).Directory(Fields(file, Shorts(NewSubfileType, 1))).Directory(Fields(file, strip, Jpeg(6)));
        var part = PdfAssemblyPart.FromImage(
            () => new MemoryStream(file.ToArray()), new PdfImagePageOptions { Metadata = PdfImageMetadataPolicy.Strip }, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)1)] });

        using var made = ImagePage.Of([PdfAssemblyPart.FromImage(() => new MemoryStream(One())), part]);

        made.Report.Entries.Select(entry => (entry.Code, (int)entry.PageIndex!)).Should().BeEquivalentTo(
            [(PdfOperationCode.ImageFramesSkipped, 1), (PdfOperationCode.ImageMetadataStripped, 1)]);
        made.Report.Entries.Single(entry => entry.Code == PdfOperationCode.ImageMetadataStripped).Message.Should().Contain("7 bytes");
    }

    [Fact]
    public void An_inserted_file_s_findings_are_at_the_pages_they_became()
    {
        var file = new TiffFile();
        _ = file.Directory(Fields(file)).Directory(Fields(file, Bytes(Icc, 1, 2, 3, 4, 5)));
        using var document = new PdfReader().Open(PdfTemplate.Build(PdfTemplate.Sound), cancellationToken: TestContext.Current.CancellationToken);

        document.Pages.InsertImage((PdfPageIndex)1, PdfImageSource.FromStream(() => new MemoryStream(file.ToArray())));
        var output = new MemoryStream();
        var saved = document.Save(output, cancellationToken: TestContext.Current.CancellationToken);

        saved.Report.Entries.Where(entry => entry.Code == PdfOperationCode.ImageColorProfileIgnored).Select(entry => (int)entry.PageIndex!).Should().Equal(2);
        using var read = new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);
        read.Pages.Count.Should().Be(3);
        ImagePage.ImageOf(read.Pages[(PdfPageIndex)2]).GetRawBytes().ToArray().Should().Equal(Data);
    }

    [Fact]
    public void The_version_is_the_one_the_neediest_frame_asks()
    {
        var file = new TiffFile();
        _ = file.Directory(Fields(file, Shorts(Compression, 5), Shorts(Bits, 16))).Directory(Fields(file));

        using var made = Open(file.ToArray(), 100).Document;

        made.Version.Should().Be(PdfVersion.Pdf15);
    }

    [Fact]
    public void Two_strips_without_their_lengths_are_not_in_the_file()
    {
        FluentActions.Invoking(() => ImagePage.Of(One(Shorts(RowsPerStrip, 36), Longs(StripOffsets, 8, 9), Without(StripByteCounts)))).Should().Throw<PdfImageException>();
    }

    [Fact]
    public void Stripping_keeps_the_tables_strips_share()
    {
        byte[] tables = ImageFiles.Segment(0xDB, 1, 2, 3);
        var strip = ImageFiles.Jpeg(144, 72, 3);

        using var made = ImagePage.Of(One(strip, Jpeg(6, [0xFF, 0xD8, .. tables, 0xFF, 0xD9])), new PdfImagePageOptions { Metadata = PdfImageMetadataPolicy.Strip });

        made.Image.GetRawBytes().ToArray().Should().Equal([0xFF, 0xD8, .. tables, .. strip[2..]]);
        made.Codes.Should().Equal(PdfOperationCode.ImageRewritten);
    }

    [Fact]
    public void A_progressive_jpeg_strip_with_bytes_that_fill_is_read()
    {
        byte[] strip = [0xFF, 0xD8, 0xFF, 0xFF, .. ImageFiles.JpegOf(ImageFiles.Frame(144, 72, 3, 0xC2))[2..]];

        using var made = ImagePage.Of(One(strip, Jpeg(6)));

        made.Image.GetRawBytes().ToArray().Should().Equal(strip);
    }

    [Theory]
    [InlineData(XResolution)]
    [InlineData(YResolution)]
    public void One_axis_of_resolution_is_taken_for_both(int missing)
    {
        using var made = ImagePage.Of(One(Without(missing)));

        (made.Page.MediaBox.Width, made.Page.MediaBox.Height).Should().Be((72, 36));
    }

    [Fact]
    public void Samples_of_no_stated_kind_are_whole_numbers_and_the_first_of_a_tag_stated_twice_counts()
    {
        var file = new TiffFile();
        var fields = Fields(file, Shorts(Compression, 5), Shorts(Bits, 8), Shorts(SampleFormat, 4));

        using var made = ImagePage.Of(file.Directory([.. fields, Shorts(Width, 999)]).ToArray());

        made.Page.MediaBox.Width.Should().Be(72);
    }

    [Theory]
    [InlineData(100, 72)]
    [InlineData(144, 50)]
    [InlineData(144, 72)]
    public void A_tile_past_one_edge_alone_is_cut_there(int width, int height)
    {
        using var made = ImagePage.Of(One(
            Shorts(Width, width), Shorts(Height, height), Shorts(Compression, 5), Shorts(Bits, 8), Shorts(TileWidth, 144), Shorts(TileLength, 72), Longs(TileOffsets, 8), Longs(TileByteCounts, 5)));

        ImagePage.Content(made.Page).Contains(" re W n", StringComparison.Ordinal).Should().Be(width < 144 || height < 72);
    }

    [Fact]
    public void Tiles_past_the_frame_are_left_out_and_said()
    {
        using var made = ImagePage.Of(One(
            Shorts(Compression, 5), Shorts(Bits, 8), Shorts(TileWidth, 144), Shorts(TileLength, 72), Longs(TileOffsets, 8, 9, 10), Longs(TileByteCounts, 1, 1, 1)));

        Images(made).Should().ContainSingle();
        made.Codes.Should().Equal(PdfOperationCode.ImageDataTruncated);
    }

    /// <summary>Gives where the directories of a big-endian file start.</summary>
    private static List<int> Directories(byte[] file)
    {
        var directories = new List<int>();

        for (var at = 4; BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(at)) is > 0 and var next; at = next + 2 + (12 * file[next + 1]))
        {
            directories.Add(next);
        }

        return directories;
    }

    private static ImageDocument Open(byte[] file, int pieces) =>
        ImageDocument.Open(PdfImageSource.FromStream(() => new MemoryStream(file)), PdfImagePageOptions.Default, PdfReaderLimits.Default with { MaxImagePieces = pieces }, default);

    private static Field[] Jpeg(int photometric, byte[]? tables = null) =>
    [
        Shorts(Compression, 7), Shorts(Photometric, photometric), Shorts(Samples, 3), Shorts(Bits, 8, 8, 8), .. tables is null ? (Field[])[] : [Bytes(JpegTables, tables)],
    ];

    private static List<(string Name, string? Width, string? Height, string? Parameters, string Data)> Images(ImagePage made) => Images(made.Page);

    private static List<(string Name, string? Width, string? Height, string? Parameters, string Data)> Images(PdfPage page)
    {
        var images = page.Resources.GetDictionary(PdfName.XObject)!;
        return
        [
            .. images.Select(entry => (PdfStream)entry.Value.Resolve()!).Zip(images, (image, entry) => (
                entry.Key.Value, ImagePage.Written(image.Dictionary.GetRaw(PdfName.Get("Width"))), ImagePage.Written(image.Dictionary.GetRaw(PdfName.Get("Height"))),
                ImagePage.Written(image.Dictionary.GetRaw(PdfName.Get("DecodeParms"))), Convert.ToHexString(image.GetRawBytes().Span))),
        ];
    }
}
