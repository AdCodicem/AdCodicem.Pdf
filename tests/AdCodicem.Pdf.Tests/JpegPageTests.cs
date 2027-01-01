using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>#1118: what the page of a JPEG file takes from its markers, and which files are refused.</summary>
public class JpegPageTests
{
    private static readonly PdfImagePageOptions TrueSize = new() { PageSize = PdfImagePageSize.TrueSize };
    private static readonly PdfImagePageOptions Stripped = new() { Metadata = PdfImageMetadataPolicy.Strip };

    [Theory]
    [InlineData(1, "/DeviceGray")]
    [InlineData(3, "/DeviceRGB")]
    [InlineData(4, "/DeviceCMYK")]
    public void The_components_give_the_color_space(int components, string space)
    {
        using var made = ImagePage.Of(ImageFiles.Jpeg(120, 80, components, ImageFiles.Jfif(1, 72, 72)));

        made["ColorSpace"].Should().Be(space);
        made["BitsPerComponent"].Should().Be("8");
        made["Width"].Should().Be("120");
        made["Height"].Should().Be("80");
        made["Filter"].Should().Be("/DCTDecode");
        made["Decode"].Should().BeNull();
        made["DecodeParms"].Should().BeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void The_inks_of_an_adobe_file_are_inverted(int transform)
    {
        using var made = ImagePage.Of(ImageFiles.Jpeg(120, 80, 4, ImageFiles.Adobe(transform)));

        made["Decode"].Should().Be("[1 0 1 0 1 0 1 0]");
    }

    [Fact]
    public void The_colors_of_an_adobe_file_of_three_components_are_not()
    {
        using var made = ImagePage.Of(ImageFiles.Jpeg(120, 80, 3, ImageFiles.Adobe(1)));

        made["Decode"].Should().BeNull();
    }

    [Fact]
    public void Components_named_rgb_are_told_to_be_untransformed_where_no_marker_says_it()
    {
        var frame = ImageFiles.Frame(120, 80, 3, names: "RGB");

        using var bare = ImagePage.Of(ImageFiles.JpegOf(frame));
        using var jfif = ImagePage.Of(ImageFiles.JpegOf(ImageFiles.Jfif(1, 72, 72), frame));
        using var adobe = ImagePage.Of(ImageFiles.JpegOf(ImageFiles.Adobe(0), frame));
        using var numbered = ImagePage.Of(ImageFiles.JpegOf(ImageFiles.Frame(120, 80, 3)));

        bare["DecodeParms"].Should().Be("<</ColorTransform 0>>");
        jfif["DecodeParms"].Should().BeNull();
        adobe["DecodeParms"].Should().BeNull();
        numbered["DecodeParms"].Should().BeNull();
    }

    [Theory]
    [InlineData(0xC0)]
    [InlineData(0xC1)]
    [InlineData(0xC2)]
    public void Baseline_extended_and_progressive_files_are_taken(int marker)
    {
        using var made = ImagePage.Of(ImageFiles.JpegOf(ImageFiles.Frame(120, 80, 3, marker)));

        made["Width"].Should().Be("120");
        made.Document.Version.Should().Be(PdfVersion.Pdf14);
    }

    [Theory]
    [InlineData(0xC3, "lossless")]
    [InlineData(0xC5, "hierarchical")]
    [InlineData(0xC6, "hierarchical")]
    [InlineData(0xC7, "hierarchical")]
    [InlineData(0xC9, "arithmetic")]
    [InlineData(0xCA, "arithmetic")]
    [InlineData(0xCB, "arithmetic")]
    [InlineData(0xCD, "hierarchical")]
    [InlineData(0xCF, "hierarchical")]
    [InlineData(0xF7, "JPEG-LS")]
    public void A_coding_dctdecode_does_not_have_is_refused(int marker, string named) =>
        Refused(ImageFiles.JpegOf(ImageFiles.Frame(120, 80, 3, marker)), PdfImageFault.Unsupported, named);

    [Fact]
    public void Another_depth_another_count_of_components_a_hierarchy_and_a_height_given_later_are_refused()
    {
        Refused(ImageFiles.JpegOf(ImageFiles.Frame(120, 80, 3, 0xC1, bits: 12)), PdfImageFault.Unsupported, "12 bits");
        Refused(ImageFiles.JpegOf(ImageFiles.Frame(120, 80, 2)), PdfImageFault.Unsupported, "2 components");
        Refused(ImageFiles.JpegOf(ImageFiles.Frame(120, 80, 5)), PdfImageFault.Unsupported, "5 components");
        Refused(ImageFiles.JpegOf(ImageFiles.Segment(0xDE, 8, 0, 80, 0, 120, 0), ImageFiles.Frame(120, 80, 3)), PdfImageFault.Unsupported, "hierarchical");
        Refused(ImageFiles.JpegOf(ImageFiles.Frame(120, 0, 3)), PdfImageFault.Unsupported, "height");
        Refused(ImageFiles.JpegOf(ImageFiles.Frame(0, 80, 3)), PdfImageFault.Damaged, "damaged");
    }

    [Theory]
    [MemberData(nameof(Damaged))]
    public void Damaged_headers_are_refused(string what, byte[] file) => Refused(file, PdfImageFault.Damaged, what);

    public static TheoryData<string, byte[]> Damaged()
    {
        var frame = ImageFiles.Frame(120, 80, 3);

        return new()
        {
            { "ends before its first scan", [0xFF, 0xD8, 0xFF] },
            { "ends before its first scan", [0xFF, 0xD8, 0xFF, 0xD9] },
            { "ends before its first scan", [0xFF, 0xD8, .. ImageFiles.Jfif(1, 72, 72)] },
            { "offset 2 runs past", [0xFF, 0xD8, 0xFF, 0xE0] },
            { "offset 2 runs past", [0xFF, 0xD8, 0xFF, 0xDB, 0, 1, 0, 0] },
            { "ends before its first scan", [0xFF, 0xD8, .. frame] },
            { "ends before its first scan", [0xFF, 0xD8, .. frame, 0xFF, 0xD9] },
            { "offset 2 runs past", [0xFF, 0xD8, 0xFF, 0xE0, 0, 9, 1, 2, 3] },
            { "offset 21 runs past", [0xFF, 0xD8, .. frame, 0xFF, 0xDA, 0xFF, 0xFF, 1] },
            { "comes before its frame", ImageFiles.JpegOf() },
            { "frame header is cut short", ImageFiles.JpegOf(ImageFiles.Segment(0xC0, 8, 0, 80, 0, 120)) },
            { "frame header is cut short", ImageFiles.JpegOf(ImageFiles.Segment(0xC0, 8, 0, 80, 0, 120, 3, 1, 0x11, 0)) },
        };
    }

    [Fact]
    public void A_file_cut_in_its_coded_data_is_carried_as_it_is()
    {
        var file = ImageFiles.Jpeg(120, 80, 3)[..^5];

        using var made = ImagePage.Of(file);

        made.Image.GetRawBytes().ToArray().Should().Equal(file);
    }

    [Fact]
    public void A_metadata_segment_whose_length_counts_less_than_itself_is_empty()
    {
        using var kept = ImagePage.Of(ImageFiles.Jpeg(144, 72, 1, [0xFF, 0xE5, 0, 0], [0xFF, 0xFE, 0, 1], ImageFiles.Jfif(1, 144, 144)));
        using var stripped = ImagePage.Of(ImageFiles.Jpeg(144, 72, 1, [0xFF, 0xE5, 0, 0], [0xFF, 0xFE, 0, 1], ImageFiles.Jfif(1, 144, 144)), Stripped);

        kept.Page.MediaBox.Should().Be(new PdfRectangle(0, 0, 72, 36));
        stripped.Image.GetRawBytes().ToArray().Should().Equal(ImageFiles.Jpeg(144, 72, 1, ImageFiles.Jfif(1, 144, 144)));
    }

    [Fact]
    public void Fill_bytes_restarts_and_stray_bytes_between_segments_are_walked_over()
    {
        using var made = ImagePage.Of(ImageFiles.JpegOf([0xFF, 0xFF, 0xFF], ImageFiles.Jfif(1, 144, 144), [0, 1, 2, 0xFF, 0, 0xFF, 0xD3, 0xFF, 0x01], ImageFiles.Frame(144, 72, 1)));

        made.Page.MediaBox.Should().Be(new PdfRectangle(0, 0, 72, 36));
    }

    [Fact]
    public void The_first_frame_header_gives_the_size()
    {
        using var made = ImagePage.Of(ImageFiles.JpegOf(ImageFiles.Frame(144, 72, 1), ImageFiles.Frame(10, 20, 3)));

        made["Width"].Should().Be("144");
        made["ColorSpace"].Should().Be("/DeviceGray");
    }

    [Fact]
    public void The_first_of_two_jfif_segments_counts()
    {
        using var made = ImagePage.Of(ImageFiles.Jpeg(144, 72, 1, ImageFiles.Jfif(1, 144, 144), ImageFiles.Jfif(1, 72, 72)), TrueSize);

        made.Page.MediaBox.Should().Be(new PdfRectangle(0, 0, 72, 36));
    }

    [Theory]
    [InlineData(1, 144, 144, 72, 36)]
    [InlineData(1, 144, 72, 72, 72)]
    [InlineData(2, 50, 50, 81.6378, 40.8189)] // 127 dots an inch
    public void The_density_of_a_jfif_segment_sizes_the_page(int unit, int x, int y, double width, double height)
    {
        using var made = ImagePage.Of(ImageFiles.Jpeg(144, 72, 1, ImageFiles.Jfif(unit, x, y)), TrueSize);

        made.Page.MediaBox.Width.Should().BeApproximately(width, 0.0001);
        made.Page.MediaBox.Height.Should().BeApproximately(height, 0.0001);
        made.Report.Entries.Should().BeEmpty();
    }

    [Theory]
    [InlineData(1, 1, 144, 72)]
    [InlineData(2, 1, 144, 144)] // twice the columns an inch: a pixel twice as high as wide
    [InlineData(1, 2, 144, 36)]
    [InlineData(0, 1, 144, 72)]
    [InlineData(1, 0, 144, 72)]
    [InlineData(101, 1, 144, 72)] // a shape no pixel has
    [InlineData(1, 101, 144, 72)]
    [InlineData(100, 1, 144, 7200)]
    public void A_jfif_segment_with_no_unit_gives_the_shape_of_the_pixels_alone(int x, int y, double width, double height)
    {
        using var made = ImagePage.Of(ImageFiles.Jpeg(144, 72, 1, ImageFiles.Jfif(0, x, y)), TrueSize with { FallbackResolution = (PdfResolution)72 });

        made.Page.MediaBox.Should().Be(new PdfRectangle(0, 0, width, height));
        made.Codes.Should().Equal(PdfOperationCode.ImageResolutionAssumed);
    }

    [Theory]
    [InlineData(9, 1)]
    [InlineData(10, 0)]
    [InlineData(20_000, 0)]
    [InlineData(20_001, 1)]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    public void A_resolution_no_image_has_is_replaced_by_the_fallback_and_reported(int density, int entries)
    {
        using var made = ImagePage.Of(ImageFiles.Jpeg(200, 200, 1, ImageFiles.Jfif(1, density, density)), TrueSize);

        made.Codes.Where(code => code == PdfOperationCode.ImageResolutionAssumed).Should().HaveCount(entries);

        if (entries == 1)
        {
            made.Report.Entries[0].Message.Should().Contain("a resolution no image has");
            made.Page.MediaBox.Width.Should().Be(150);
        }
    }

    [Theory]
    [InlineData(2, 144u, 1u, 144u, 1u, 72, 36, false)]
    [InlineData(2, 1440u, 10u, 1440u, 10u, 72, 36, true)]
    [InlineData(3, 50u, 1u, 50u, 1u, 81.6378, 40.8189, false)]
    [InlineData(null, 144u, 1u, 144u, 1u, 72, 36, false)] // inches unless told
    public void The_resolution_of_an_exif_segment_sizes_the_page(int? unit, uint xOver, uint xUnder, uint yOver, uint yUnder, double width, double height, bool little)
    {
        using var made = ImagePage.Of(ImageFiles.Jpeg(144, 72, 1, ImageFiles.Exif(null, (xOver, xUnder), (yOver, yUnder), unit, little)));

        made.Page.MediaBox.Width.Should().BeApproximately(width, 0.0001);
        made.Page.MediaBox.Height.Should().BeApproximately(height, 0.0001);
        made.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void One_axis_of_an_exif_resolution_stands_for_both_and_neither_or_a_zero_divisor_for_none()
    {
        using var across = ImagePage.Of(ImageFiles.Jpeg(144, 72, 1, ImageFiles.Exif(null, x: (144, 1))));
        using var down = ImagePage.Of(ImageFiles.Jpeg(144, 72, 1, ImageFiles.Exif(null, y: (144, 1))));
        using var zero = ImagePage.Of(ImageFiles.Jpeg(144, 72, 1, ImageFiles.Exif(null, (144, 0), (144, 0))));
        using var half = ImagePage.Of(ImageFiles.Jpeg(144, 72, 1, ImageFiles.Exif(null, (144, 0), (144, 1))));
        using var unitless = ImagePage.Of(ImageFiles.Jpeg(144, 72, 1, ImageFiles.Exif(null, (144, 1), (144, 1), unit: 1)));

        across.Page.MediaBox.Should().Be(new PdfRectangle(0, 0, 72, 36));
        down.Page.MediaBox.Should().Be(new PdfRectangle(0, 0, 72, 36));
        half.Page.MediaBox.Should().Be(new PdfRectangle(0, 0, 72, 36));
        zero.Codes.Should().Equal(PdfOperationCode.ImageResolutionAssumed);
        unitless.Codes.Should().Equal(PdfOperationCode.ImageResolutionAssumed);
    }

    [Fact]
    public void The_jfif_density_goes_before_the_exif_resolution_where_it_is_one()
    {
        using var both = ImagePage.Of(ImageFiles.Jpeg(144, 72, 1, ImageFiles.Jfif(1, 144, 144), ImageFiles.Exif(null, (72, 1), (72, 1))));
        using var absurd = ImagePage.Of(ImageFiles.Jpeg(144, 72, 1, ImageFiles.Jfif(1, 1, 1), ImageFiles.Exif(null, (72, 1), (72, 1))));

        both.Page.MediaBox.Width.Should().Be(72);
        absurd.Page.MediaBox.Width.Should().Be(144);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(9)]
    public void An_orientation_exif_does_not_have_is_none(int orientation)
    {
        using var made = ImagePage.Of(ImageFiles.Jpeg(100, 50, 1, ImageFiles.Jfif(1, 72, 72), ImageFiles.Exif(orientation)));

        made.Matrix.Should().Equal(100, 0, 0, 50, 0, 0);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    [InlineData(8, true)]
    [InlineData(9, true)]
    [InlineData(2, false)]
    [InlineData(7, false)]
    [InlineData(13, false)]
    public void An_orientation_and_a_unit_of_any_integer_type_are_read(int type, bool read)
    {
        foreach (var little in (bool[])[false, true])
        {
            // 254 dots a centimeter where the unit is read, 254 an inch where it is not.
            using var made = ImagePage.Of(ImageFiles.Jpeg(127, 254, 1, ImageFiles.Exif(6, (254, 1), (254, 1), 3, little, type)));

            made.Page.MediaBox.Should().Be(read ? new PdfRectangle(0, 0, 28.3465, 14.1732) : new PdfRectangle(0, 0, 36, 72));
        }
    }

    [Theory]
    [InlineData(8, 0xFFFE)]
    [InlineData(9, -6)]
    public void A_negative_orientation_is_none(int type, int orientation)
    {
        using var made = ImagePage.Of(ImageFiles.Jpeg(100, 50, 1, ImageFiles.Jfif(1, 72, 72), ImageFiles.Exif(orientation, whole: type)));

        made.Matrix.Should().Equal(100, 0, 0, 50, 0, 0);
    }

    [Fact]
    public void An_orientation_exif_does_not_have_leaves_the_one_before_it()
    {
        byte[] directory = [.. "Exif\0\0MM"u8, 0, 42, 0, 0, 0, 8, 0, 2, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, 3, 0, 0, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, 0, 0, 0];

        using var made = ImagePage.Of(ImageFiles.Jpeg(100, 50, 1, ImageFiles.Jfif(1, 72, 72), ImageFiles.Segment(0xE1, directory)));

        made.Matrix.Should().Equal(-100, 0, 0, -50, 100, 50);
    }

    [Fact]
    public void The_first_exif_segment_speaks_and_an_app1_segment_of_another_kind_does_not()
    {
        using var made = ImagePage.Of(ImageFiles.Jpeg(100, 50, 1, ImageFiles.Jfif(1, 72, 72), ImageFiles.Segment(0xE1, [.. "http://ns.adobe.com/xap/1.0/\0"u8]), ImageFiles.Exif(3), ImageFiles.Exif(6)));

        made.Matrix.Should().Equal(-100, 0, 0, -50, 100, 50);
    }

    [Theory]
    [InlineData(1, "GRAY", 1)]
    [InlineData(3, "RGB", 1)]
    [InlineData(3, "RGB", 3)]
    [InlineData(4, "CMYK", 2)]
    public void An_icc_profile_becomes_the_color_space_joined_from_its_pieces(int components, string space, int pieces)
    {
        var profile = ImageFiles.Icc(space);
        var chunks = profile.Chunk((profile.Length + pieces - 1) / pieces).Select((piece, index) => ImageFiles.IccSegment(index + 1, pieces, piece)).ToArray();

        // The pieces are joined by their numbers, whatever their order in the file.
        using var made = ImagePage.Of(ImageFiles.Jpeg(120, 80, components, [ImageFiles.Jfif(1, 72, 72), .. chunks.Reverse()]));

        var array = (PdfArray)made.Image.Dictionary.Get(PdfName.Get("ColorSpace"))!;
        array[0].Should().Be(PdfName.Get("ICCBased"));
        var stream = (PdfStream)array[1].Resolve()!;
        stream.GetRawBytes().ToArray().Should().Equal(profile);
        stream.Dictionary.GetInteger(PdfName.Get("N")).Should().Be(components);
        stream.Dictionary.GetName(PdfName.Get("Alternate"))!.Value.Should().Be(components switch { 1 => "DeviceGray", 3 => "DeviceRGB", _ => "DeviceCMYK" });
        made.Report.Entries.Should().BeEmpty();
    }

    [Theory]
    [InlineData(2, 0x40, 4)]
    [InlineData(4, 0x00, 5)]
    [InlineData(4, 0x10, 6)]
    [InlineData(4, 0x20, 7)]
    [InlineData(4, 0x40, 7)]
    public void The_version_of_a_profile_raises_the_documents(byte major, byte minor, int version)
    {
        using var made = ImagePage.Of(ImageFiles.Jpeg(120, 80, 3, ImageFiles.IccSegment(1, 1, ImageFiles.Icc("RGB", major: major, minor: minor))));

        made.Document.Version.Should().Be(PdfVersion.Create($"1.{version}"));
    }

    public static TheoryData<string, byte[][]> UnusableProfiles()
    {
        var profile = ImageFiles.Icc("RGB");
        var unsigned = ImageFiles.Icc("RGB");
        unsigned[36] = 0;
        var overlong = ImageFiles.Icc("RGB");
        overlong[3]++;

        return new()
        {
            { "piece of it is missing", [ImageFiles.IccSegment(1, 2, profile)] },
            { "piece of it is missing", [ImageFiles.IccSegment(0, 1, profile)] },
            { "piece of it is missing", [ImageFiles.IccSegment(2, 1, profile)] },
            { "piece of it is missing", [ImageFiles.IccSegment(1, 1, profile), ImageFiles.IccSegment(1, 1, profile)] },
            { "piece of it is missing", [ImageFiles.IccSegment(1, 2, profile[..100]), ImageFiles.IccSegment(2, 3, profile[100..])] },
            { "piece of it is missing", [ImageFiles.IccSegment(1, 1, profile), ImageFiles.IccSegment(2, 1, 1)] },
            { "piece of it is missing", [ImageFiles.IccSegment(1, 1, profile), ImageFiles.IccSegment(0, 1, 1)] },
            { "piece of it is missing", [ImageFiles.IccSegment(1, 3, profile[..100]), ImageFiles.IccSegment(2, 2, profile[100..])] },
            { "it is damaged", [ImageFiles.IccSegment(1, 1, profile[..127])] },
            { "it is damaged", [ImageFiles.IccSegment(1, 1)] },
            { "it is damaged", [ImageFiles.IccSegment(1, 1, unsigned)] },
            { "it is damaged", [ImageFiles.IccSegment(1, 1, overlong)] },
            { "another kind than the image's", [ImageFiles.IccSegment(1, 1, ImageFiles.Icc("CMYK"))] },
            { "another kind than the image's", [ImageFiles.IccSegment(1, 1, ImageFiles.Icc("Lab"))] },
            { "not a profile of a device's colors", [ImageFiles.IccSegment(1, 1, ImageFiles.Icc("RGB", "link"))] },
            { "its version", [ImageFiles.IccSegment(1, 1, ImageFiles.Icc("RGB", major: 5))] },
        };
    }

    [Theory]
    [MemberData(nameof(UnusableProfiles))]
    public void A_profile_that_cannot_be_used_gives_way_to_the_device_space_and_is_reported(string why, byte[][] segments)
    {
        using var made = ImagePage.Of(ImageFiles.Jpeg(120, 80, 3, [ImageFiles.Jfif(1, 72, 72), .. segments]));

        made["ColorSpace"].Should().Be("/DeviceRGB");
        var entry = made.Report.Entries.Should().ContainSingle().Which;
        entry.Code.Should().Be(PdfOperationCode.ImageColorProfileIgnored);
        entry.Message.Should().Contain(why);
    }

    [Fact]
    public void Stripping_leaves_out_the_metadata_and_what_follows_the_image()
    {
        var (jfif, adobe, icc, frame) = (ImageFiles.Jfif(1, 144, 144), ImageFiles.Adobe(1), ImageFiles.IccSegment(1, 1, ImageFiles.Icc("RGB")), ImageFiles.Frame(144, 72, 3));
        var file = ImageFiles.JpegOf(jfif, ImageFiles.Exif(6), ImageFiles.Segment(0xFE, [.. "a comment"u8]), icc, ImageFiles.Segment(0xED, [.. "Photoshop 3.0\0"u8]), adobe, ImageFiles.Segment(0xE2, [.. "MPF\0"u8]), frame);
        byte[] trailed = [.. file, .. ImageFiles.Jpeg(10, 10, 1)];

        using var made = ImagePage.Of(trailed, Stripped);

        var bare = ImageFiles.JpegOf(jfif, icc, adobe, frame);
        made.Image.GetRawBytes().ToArray().Should().Equal(bare);
        made.Matrix.Should().Equal(0, -72, 36, 0, 0, 72);
        var entry = made.Report.Entries.Should().ContainSingle().Which;
        entry.Code.Should().Be(PdfOperationCode.ImageMetadataStripped);
        entry.Message.Should().Contain($"{trailed.Length - bare.Length} bytes");
    }

    [Fact]
    public void Stripping_keeps_a_jfif_segment_without_its_thumbnail()
    {
        var file = ImageFiles.Jpeg(144, 72, 3, ImageFiles.Jfif(1, 144, 144, thumbnail: 4));

        using var made = ImagePage.Of(file, Stripped);

        made.Image.GetRawBytes().ToArray().Should().Equal(ImageFiles.Jpeg(144, 72, 3, ImageFiles.Jfif(1, 144, 144)));
        made.Codes.Should().Equal(PdfOperationCode.ImageMetadataStripped);
    }

    [Fact]
    public void Stripping_leaves_out_metadata_between_two_scans_and_keeps_their_tables()
    {
        var scan = ImageFiles.Segment(0xDA, 1, 1, 0, 0, 63, 0);
        byte[] tail = [.. ImageFiles.Segment(0xC4, 0, 1, 2), .. scan, 9, 0xFF, 0, 8, 0xFF, 0xD9];
        byte[] start = [0xFF, 0xD8, .. ImageFiles.Frame(144, 72, 3, 0xC2), .. scan, 1, 2];

        using var made = ImagePage.Of([.. start, .. ImageFiles.Segment(0xFE, 65, 66), .. tail], Stripped);

        made.Image.GetRawBytes().ToArray().Should().Equal([.. start, .. tail]);
    }

    [Fact]
    public void Stripping_a_file_that_holds_no_metadata_keeps_its_bytes_and_reports_nothing()
    {
        var file = ImageFiles.Jpeg(144, 72, 3, ImageFiles.Jfif(1, 144, 144));

        using var made = ImagePage.Of(file, Stripped);

        made.Image.GetRawBytes().ToArray().Should().Equal(file);
        made.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void Stripping_a_file_cut_in_its_coded_data_keeps_what_it_holds_of_it()
    {
        byte[] whole = ImageFiles.Jpeg(144, 72, 3, ImageFiles.Jfif(1, 144, 144));
        var cut = whole[..^4];

        using var data = ImagePage.Of(cut, Stripped);
        using var segment = ImagePage.Of([.. cut, 0xFF, 0xFE, 0, 90, 1], Stripped);

        data.Image.GetRawBytes().ToArray().Should().Equal(cut);
        segment.Image.GetRawBytes().ToArray().Should().Equal([.. cut, 0xFF, 0xFE, 0, 90, 1], "past the first scan, what no marker follows is data");
        data.Codes.Should().Equal(PdfOperationCode.ImageDataTruncated);
    }

    [Theory]
    [InlineData(0xC3, 0, 4)] // A frame header of another coding, whose length fits.
    [InlineData(0xDE, 0, 4)]
    [InlineData(0xF7, 0, 4)]
    [InlineData(0x35, 0xF0, 0)] // A reserved code, and a length past the end of the file.
    [InlineData(0xE1, 0xF0, 0)]
    [InlineData(0xE1, 0, 5)] // Metadata by its code and its length, that ends within the data.
    [InlineData(0xE1, 0, 0)]
    [InlineData(0xDB, 0xF0, 0)]
    [InlineData(0xC4, 0, 5)]
    public void Stripping_a_file_damaged_in_its_coded_data_keeps_all_of_it(int marker, int high, int low)
    {
        var header = ImageFiles.Jpeg(144, 72, 3, ImageFiles.Jfif(1, 144, 144))[..^9];
        byte[] file = [.. header, 0x12, 0xFF, (byte)marker, (byte)high, (byte)low, 1, 2, 3, 4, 5, 6, 7, 0xFF, 0xD0, 8, 9, 0xFF, 0xD9];

        using var made = ImagePage.Of([.. file, 1, 2, 3], Stripped);

        made.Image.GetRawBytes().ToArray().Should().Equal(file, "a decoder finds its way again at the next restart");
        made.Codes.Should().Equal(PdfOperationCode.ImageMetadataStripped);
    }

    [Fact]
    public void Stripping_takes_a_stuffed_byte_for_no_marker_and_a_length_for_one_where_it_is()
    {
        var header = ImageFiles.Jpeg(144, 72, 3, ImageFiles.Jfif(1, 144, 144))[..^9];
        byte[] stuffed = [.. header, 0xFF, 0xFE, 0, 4, 1, 2, 0xFF, 0, 3, 0xFF, 0xD9];
        byte[] ended = [.. header, 1, 0xFF, 0xFE, 0xFF, 0xD9];

        using var first = ImagePage.Of(stuffed, Stripped);
        using var second = ImagePage.Of([.. ended, 1, 2, 3], Stripped);

        first.Image.GetRawBytes().ToArray().Should().Equal(stuffed);
        second.Image.GetRawBytes().ToArray().Should().Equal(ended);
    }

    [Theory]
    [InlineData(16 * 1024 - 2)]
    [InlineData(16 * 1024 - 1)]
    [InlineData(16 * 1024)]
    public void Stripping_finds_a_marker_across_what_two_reads_hold(int end)
    {
        var header = ImageFiles.Jpeg(144, 72, 3)[..^9];
        byte[] start = [.. header, 1];
        byte[] file = [.. start, .. ImageFiles.Segment(0xFE, new byte[end - start.Length - 4]), 0xFF, 0xD9];

        using var made = ImagePage.Of(file, Stripped);

        made.Image.GetRawBytes().ToArray().Should().Equal([.. start, 0xFF, 0xD9]);
    }

    [Fact]
    public void A_segment_too_short_for_what_its_name_says_is_not_read_as_it()
    {
        // Each one byte short of the least it holds: a density, a piece of a profile, inks, a directory.
        using var density = ImagePage.Of(ImageFiles.Jpeg(144, 72, 1, ImageFiles.Segment(0xE0, [.. "JFIF\0"u8, 1, 2, 1, 0, 144, 0, 144, 0])));
        using var profile = ImagePage.Of(ImageFiles.Jpeg(144, 72, 1, ImageFiles.Jfif(1, 72, 72), ImageFiles.Segment(0xE2, [.. "ICC_PROFILE\0"u8, 1])));
        using var inks = ImagePage.Of(ImageFiles.Jpeg(144, 72, 4, ImageFiles.Segment(0xEE, [.. "Adobe"u8, 0, 100, 0, 0, 0, 0])));
        using var exif = ImagePage.Of(ImageFiles.Jpeg(100, 50, 1, ImageFiles.Jfif(1, 72, 72), ImageFiles.Segment(0xE1, [.. "Exif\0\0"u8]), ImageFiles.Exif(3)));

        density.Codes.Should().Equal(PdfOperationCode.ImageResolutionAssumed);
        profile.Report.Entries.Should().BeEmpty();
        inks["Decode"].Should().BeNull();
        exif.Matrix.Should().Equal(-100, 0, 0, -50, 100, 50);
    }

    public static TheoryData<string, byte[]> ShortDirectories()
    {
        byte[] orientation = [0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, 3, 0, 0];
        byte[] resolution = [0x01, 0x1A, 0, 5, 0, 0, 0, 1];

        return new()
        {
            { "a header one byte short", [.. "MM"u8, 0, 42, 0, 0, 0] },
            { "a directory at the last byte", [.. "MM"u8, 0, 42, 0, 0, 0, 8, 0] },
            { "a directory past the end", [.. "MM"u8, 0, 42, 0xFF, 0xFF, 0xFF, 0xFF, 0, 0] },
            { "an entry past the count", [.. "MM"u8, 0, 42, 0, 0, 0, 8, 0, 0, .. orientation] },
            { "an entry one byte short", [.. "MM"u8, 0, 42, 0, 0, 0, 8, 0, 1, .. resolution, 0, 0, 0] },
            { "a quotient one byte short", [.. "MM"u8, 0, 42, 0, 0, 0, 8, 0, 1, .. resolution, 0, 0, 0, 22, 0, 0, 0, 144, 0, 0, 0] },
        };
    }

    [Theory]
    [MemberData(nameof(ShortDirectories))]
    public void An_exif_directory_cut_short_states_nothing(string what, byte[] tiff)
    {
        using var made = ImagePage.Of(ImageFiles.Jpeg(96, 48, 1, ImageFiles.Segment(0xE1, [.. "Exif\0\0"u8, .. tiff])));

        made.Matrix.Should().Equal([72, 0, 0, 36, 0, 0], what);
        made.Codes.Should().Equal([PdfOperationCode.ImageResolutionAssumed], what);
    }

    [Fact]
    public void Stripping_reads_nothing_of_the_page_past_the_first_scan()
    {
        var scan = ImageFiles.Segment(0xDA, 1, 1, 0, 0, 63, 0);
        byte[] start = [0xFF, 0xD8, .. ImageFiles.Frame(144, 72, 4), .. scan, 1];
        byte[] file = [.. start, .. ImageFiles.Jfif(1, 144, 144), .. ImageFiles.Exif(6), .. ImageFiles.Adobe(2), 0xFF, 0xD9];

        using var made = ImagePage.Of(file, Stripped);
        using var kept = ImagePage.Of(file);

        made.Image.GetRawBytes().ToArray().Should().Equal([.. start, 0xFF, 0xD9]);
        made["Decode"].Should().BeNull();
        made.Page.MediaBox.Should().Be(kept.Page.MediaBox);
        made.Matrix.Should().Equal(kept.Matrix);
    }

    [Fact]
    public void Stripping_leaves_out_the_bytes_between_two_segments()
    {
        // An EXIF segment whose length is too short leaves its end between two segments.
        var exif = ImageFiles.Exif(6, unit: 2);
        exif[3] -= 8;

        using var made = ImagePage.Of(ImageFiles.Jpeg(144, 72, 1, exif, [.. "a secret"u8], ImageFiles.Jfif(1, 144, 144)), Stripped);

        made.Image.GetRawBytes().ToArray().Should().Equal(ImageFiles.Jpeg(144, 72, 1, ImageFiles.Jfif(1, 144, 144)));
    }

    [Fact]
    public void Stripping_finds_segments_past_what_one_read_holds()
    {
        // Segments of 60,000 bytes one after another, each past the last buffer: comments, then tables that stay.
        var header = ImageFiles.Jpeg(144, 72, 3)[..^9];
        var comment = ImageFiles.Segment(0xFE, new byte[60_000]);
        var table = ImageFiles.Segment(0xDB, new byte[60_000]);

        using var made = ImagePage.Of([.. header, 1, .. comment, .. table, .. comment, .. comment, .. table, 2, 0xFF, 0xD9], Stripped);

        made.Image.GetRawBytes().ToArray().Should().Equal([.. header, 1, .. table, .. table, 2, 0xFF, 0xD9]);
    }

    [Fact]
    public void Stripping_coded_data_that_looks_like_segments_reads_the_file_a_few_times_at_most()
    {
        // Every four bytes, a comment whose end lies 60,000 bytes ahead, within data.
        var data = new byte[4 * 1024 * 1024];

        for (var i = 0; i < data.Length; i += 4)
        {
            (data[i], data[i + 1], data[i + 2], data[i + 3]) = (0xFF, 0xFE, 0xEA, 0x61);
        }

        byte[] file = [.. ImageFiles.Jpeg(144, 72, 3)[..^9], .. data, 0xFF, 0xD9];
        var stream = new SparseStream(file, file.Length);

        _ = new PdfAssembler().Analyze([PdfAssemblyPart.FromImage(() => stream, Stripped)]);

        stream.BytesRead.Should().BeLessThan(3L * file.Length);
    }

    [Fact]
    public void A_profile_past_the_first_scan_is_not_read()
    {
        var scan = ImageFiles.Segment(0xDA, 1, 1, 0, 0, 63, 0);
        byte[] file = [0xFF, 0xD8, .. ImageFiles.Jfif(1, 72, 72), .. ImageFiles.Frame(144, 72, 3), .. scan, 1, .. ImageFiles.IccSegment(1, 1, ImageFiles.Icc("RGB")), 0xFF, 0xD9];

        using var made = ImagePage.Of(file, Stripped);

        made["ColorSpace"].Should().Be("/DeviceRGB");
    }

    [Fact]
    public void An_image_in_more_pieces_than_the_guard_is_refused_and_the_guard_named()
    {
        // Each comment between two segments kept cuts the file once more: the start, then a table each.
        var segments = Enumerable.Range(0, 9).SelectMany(_ => (byte[][])[ImageFiles.Segment(0xFE, 1), ImageFiles.Segment(0xDB, 1)]).ToArray();
        var file = ImageFiles.Jpeg(144, 72, 3, segments);
        PdfAssemblyOptions Limits(int pieces) => new() { ReaderOptions = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxImagePieces = pieces } } };
        var part = PdfAssemblyPart.FromImage(() => new MemoryStream(file), Stripped);

        using var made = ImagePage.Of([part], Limits(10));
        var refused = () => new PdfAssembler(Limits(9)).Analyze([part]);

        made.Image.GetRawBytes().Length.Should().Be(file.Length - (9 * 5));
        refused.Should().Throw<PdfLimitExceededException>().WithMessage("*PdfReaderLimits.MaxImagePieces*").Which.Code.Should().Be(PdfDiagnosticCode.LimitImagePieces);
    }

    [Fact]
    public void Metadata_segments_one_after_another_cut_the_file_once()
    {
        var file = ImageFiles.Jpeg(144, 72, 3, ImageFiles.Segment(0xFE, 1), ImageFiles.Segment(0xFE, 2), ImageFiles.Segment(0xFE, 3));
        var options = new PdfAssemblyOptions { ReaderOptions = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxImagePieces = 2 } } };

        using var made = ImagePage.Of([PdfAssemblyPart.FromImage(() => new MemoryStream(file), Stripped)], options);

        made.Image.GetRawBytes().ToArray().Should().Equal(ImageFiles.Jpeg(144, 72, 3));
    }

    private static void Refused(byte[] file, PdfImageFault fault, string named)
    {
        foreach (var options in (PdfImagePageOptions[])[PdfImagePageOptions.Default, Stripped])
        {
            var analyze = () => new PdfAssembler().Analyze([PdfAssemblyPart.FromImage(() => new MemoryStream(file), options)]);

            analyze.Should().Throw<PdfImageException>().WithMessage($"*{named}*").Which.Fault.Should().Be(fault);
        }
    }
}
