using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>#1118: what the page of a JPEG 2000 file takes from its boxes and its codestream, and which files are refused.</summary>
public class Jpeg2000PageTests
{
    private static readonly PdfImagePageOptions Stripped = new() { Metadata = PdfImageMetadataPolicy.Strip };
    private static readonly byte[] Meters = ImageFiles.Resolutions(("resc", 5669, 5669, 0)); // 144 dots an inch, nearly

    [Fact]
    public void A_jp2_file_says_its_colors_itself_and_raises_the_version_to_1_5()
    {
        var file = ImageFiles.Jp2([ImageFiles.Colors(16), Meters], ImageFiles.Box("jp2c", ImageFiles.Codestream(144, 72, 3)));

        using var made = ImagePage.Of(file);

        made.Image.GetRawBytes().ToArray().Should().Equal(file);
        (made["Filter"], made["Width"], made["Height"]).Should().Be(("/JPXDecode", "144", "72"));
        (made["ColorSpace"], made["BitsPerComponent"], made["SMaskInData"]).Should().Be((null, null, null));
        made.Page.MediaBox.Width.Should().BeApproximately(72, 0.01);
        made.Page.MediaBox.Height.Should().BeApproximately(36, 0.01);
        made.Report.Entries.Should().BeEmpty();
        made.Document.Version.Should().Be(PdfVersion.Pdf15);
    }

    [Theory]
    [InlineData(1, "/DeviceGray")]
    [InlineData(3, "/DeviceRGB")]
    [InlineData(4, "/DeviceCMYK")]
    public void A_raw_codestream_takes_the_device_space_of_its_components_and_says_so(int components, string space)
    {
        var file = ImageFiles.Codestream(144, 72, components);

        using var made = ImagePage.Of(file);

        made.Image.GetRawBytes().ToArray().Should().Equal(file);
        made["ColorSpace"].Should().Be(space);
        made.Codes.Should().Equal(PdfOperationCode.ImageColorAssumed, PdfOperationCode.ImageResolutionAssumed);
    }

    [Fact]
    public void A_file_that_says_no_colors_is_refused_where_its_components_do_not_tell_them() =>
        Refused(ImageFiles.Codestream(144, 72, 2), PdfImageFault.Unsupported, "2 components");

    [Fact]
    public void The_capture_resolution_goes_before_the_display_one_and_an_absurd_one_gives_way()
    {
        using var both = Made([ImageFiles.Resolutions(("resd", 2835, 2835, 0), ("resc", 5669, 5669, 0))]);
        using var display = Made([ImageFiles.Resolutions(("resd", 2835, 2835, 0))]);
        using var absurd = Made([ImageFiles.Resolutions(("resc", 1, 1, 0), ("resd", 2835, 2835, 0))]);
        using var neither = Made([ImageFiles.Resolutions(("resc", 1, 1, 0))]);
        using var scaled = Made([ImageFiles.Resolutions(("resc", 5669, 28345, -1))]);

        both.Page.MediaBox.Width.Should().BeApproximately(72, 0.01);
        display.Page.MediaBox.Width.Should().BeApproximately(144, 0.02);
        absurd.Page.MediaBox.Width.Should().BeApproximately(144, 0.02);
        neither.Codes.Should().Equal(PdfOperationCode.ImageResolutionAssumed);
        scaled.Page.MediaBox.Width.Should().BeApproximately(144, 0.02, "columns after rows, each with its power of ten");
        scaled.Page.MediaBox.Height.Should().BeApproximately(360, 0.05);
    }

    [Fact]
    public void A_resolution_box_cut_short_or_over_zero_states_none()
    {
        using var brief = Made([ImageFiles.Box("res ", ImageFiles.Box("resc", 0, 1, 2))]);
        using var zero = Made([ImageFiles.Box("res ", ImageFiles.Box("resc", 1, 0, 0, 0, 1, 0, 0, 0, 0, 0))]);

        brief.Codes.Should().Equal(PdfOperationCode.ImageResolutionAssumed);
        zero.Codes.Should().Equal(PdfOperationCode.ImageResolutionAssumed);
    }

    [Theory]
    [InlineData(1, 0, "1")]
    [InlineData(2, 0, "2")]
    [InlineData(1, 1, null)] // the opacity of one color
    [InlineData(0, 1, null)]
    public void An_opacity_channel_of_the_whole_image_is_used(byte type, byte association, string? expected)
    {
        var channels = ImageFiles.Box("cdef", 0, 2, 0, 0, 0, 0, 0, 1, 0, 1, 0, type, 0, association);

        using var made = Made([channels, Meters]);

        made["SMaskInData"].Should().Be(expected);
    }

    [Fact]
    public void The_opacity_of_an_image_that_says_no_colors_is_not_counted_among_them()
    {
        var channels = ImageFiles.Box("cdef", 0, 1, 0, 3, 0, 1, 0, 0);
        var file = ImageFiles.Jp2([channels, Meters], ImageFiles.Box("jp2c", ImageFiles.Codestream(144, 72, 4)));

        using var made = ImagePage.Of(file);

        made["ColorSpace"].Should().Be("/DeviceRGB");
        made["SMaskInData"].Should().Be("1");
        made.Codes.Should().Equal(PdfOperationCode.ImageColorAssumed);
    }

    public static TheoryData<string, byte[]> Extended()
    {
        var codestream = ImageFiles.Box("jp2c", ImageFiles.Codestream(144, 72, 3));
        byte[][] header = [ImageFiles.Colors(16), Meters];
        byte[] jpx = [.. ImageFiles.Signature, .. ImageFiles.Box("ftyp", [.. "jpx "u8, 0, 0, 0, 0, .. "jpxb"u8]), .. ImageFiles.Box("jp2h", [.. ImageFiles.Colors(16), .. Meters]), .. codestream];

        return new()
        {
            { "several codestreams", ImageFiles.Jp2(header, codestream, codestream) },
            { "several codestreams", ImageFiles.Jp2(header, ImageFiles.Box("jpch"), codestream) },
            { "several codestreams", ImageFiles.Jp2(header, ImageFiles.Box("jplh"), codestream) },
            { "several codestreams", ImageFiles.Jp2(header, ImageFiles.Box("comp"), codestream) },
            { "fragments", ImageFiles.Jp2(header, codestream, ImageFiles.Box("ftbl")) },
            { "brand", jpx },
            { "method of part 2", ImageFiles.Jp2([ImageFiles.Colors(16, method: 3), Meters], codestream) },
            { "extensions of part 2", ImageFiles.Jp2(header, ImageFiles.Box("jp2c", ImageFiles.Codestream(144, 72, 3, 0x8000))) },
            { "high-throughput", ImageFiles.Jp2(header, ImageFiles.Box("jp2c", ImageFiles.Codestream(144, 72, 3, 0x4000))) },
        };
    }

    [Theory]
    [MemberData(nameof(Extended))]
    public void A_file_past_the_baseline_is_carried_unchanged_and_reported(string what, byte[] file)
    {
        using var made = ImagePage.Of(file);

        made.Image.GetRawBytes().ToArray().Should().Equal(file);
        var entry = made.Report.Entries.Should().ContainSingle().Which;
        entry.Code.Should().Be(PdfOperationCode.ImageExtensionsCarried);
        entry.Message.Should().Contain(what);
    }

    [Fact]
    public void A_file_compatible_with_the_baseline_or_that_gives_one_color_method_it_has_is_not_reported()
    {
        var codestream = ImageFiles.Box("jp2c", ImageFiles.Codestream(144, 72, 3));
        byte[] compatible = [.. ImageFiles.Signature, .. ImageFiles.Box("ftyp", [.. "jpx "u8, 0, 0, 0, 0, .. "jpxb"u8, .. "jp2 "u8]), .. ImageFiles.Box("jp2h", [.. ImageFiles.Colors(16, method: 4), .. ImageFiles.Colors(0, method: 2), .. Meters]), .. codestream];

        using var made = ImagePage.Of(compatible);

        made.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void A_box_whose_length_is_of_eight_bytes_or_goes_to_the_end_is_read()
    {
        var codestream = ImageFiles.Codestream(144, 72, 3);
        var start = ImageFiles.Jp2([ImageFiles.Colors(16), Meters]);
        byte[] extended = [.. start, 0, 0, 0, 1, .. "jp2c"u8, 0, 0, 0, 0, 0, 0, 0, (byte)(16 + codestream.Length), .. codestream, .. ImageFiles.Box("xml ", 65)];
        byte[] open = [.. start, 0, 0, 0, 0, .. "jp2c"u8, .. codestream];

        using var first = ImagePage.Of(extended, Stripped);
        using var second = ImagePage.Of(open, Stripped);

        first.Image.GetRawBytes().ToArray().Should().Equal(extended[..^9]);
        second.Image.GetRawBytes().ToArray().Should().Equal(open);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_file_cut_in_its_codestream_is_carried_and_reported(bool extended)
    {
        var codestream = ImageFiles.Codestream(144, 72, 3);
        byte[] box = extended ? [0, 0, 0, 1, .. "jp2c"u8, 1, 0, 0, 0, 0, 0, 0, 0, .. codestream] : [0, 1, 0, 0, .. "jp2c"u8, .. codestream];
        byte[] file = [.. ImageFiles.Jp2([ImageFiles.Colors(16), Meters]), .. box];

        using var made = ImagePage.Of(file);

        made.Image.GetRawBytes().ToArray().Should().Equal(file);
        made.Codes.Should().Equal(PdfOperationCode.ImageDataTruncated);
    }

    public static TheoryData<string, byte[]> Damaged()
    {
        var start = ImageFiles.Jp2([ImageFiles.Colors(16)]);
        var none = ImageFiles.Codestream(144, 72, 3);
        none[8 + 7] = 0; // the grid's width, under the image's offset
        none[8 + 6] = 0;
        var wide = ImageFiles.Codestream(144, 72, 3);
        wide[8] = 0xFF;
        var high = ImageFiles.Codestream(144, 72, 3);
        high[12] = 0xFF;

        return new()
        {
            { "no codestream", start },
            { "no codestream", ImageFiles.Signature },
            { "no codestream", [.. start, 0, 0, 0, 7, .. "jp2c"u8, .. ImageFiles.Codestream(144, 72, 3)] },
            { "no codestream", [.. start, 0, 0, 0, 1, .. "jp2c"u8] },
            { "no codestream", [.. start, 0, 0, 0, 1, .. "jp2c"u8, 0, 0, 0, 0, 0, 0, 0, 15, .. ImageFiles.Codestream(144, 72, 3)] },
            { "no size marker", [.. start, .. ImageFiles.Box("jp2c", 1, 2, 3)] },
            { "no size marker", [.. start, .. ImageFiles.Box("jp2c", new byte[60])] },
            { "no size marker", ImageFiles.Codestream(144, 72, 3)[..41] },
            { "gives no size", ImageFiles.Codestream(144, 72, 0) },
            { "gives no size", none },
            { "gives no size", wide },
            { "gives no size", high },
            { "no size marker", [.. start, .. ImageFiles.Box("jp2c", ImageFiles.Codestream(144, 72, 3)[..41]), .. new byte[60]] },
            { "gives no size", ImageFiles.Codestream(0, 72, 3) },
            { "gives no size", ImageFiles.Codestream(144, 0, 3) },
        };
    }

    [Theory]
    [MemberData(nameof(Damaged))]
    public void Damaged_headers_are_refused(string what, byte[] file) => Refused(file, PdfImageFault.Damaged, what);

    [Fact]
    public void Stripping_leaves_out_the_boxes_and_the_comments_no_pixel_needs()
    {
        var comment = ImageFiles.Segment(0x64, 0, 1, 65, 66, 67);
        var table = ImageFiles.Segment(0x5C, 0, 1, 2);
        byte[][] header = [ImageFiles.Colors(16), Meters];
        var file = ImageFiles.Jp2(header, ImageFiles.Box("xml ", [.. "<gps/>"u8]), ImageFiles.Box("jp2c", ImageFiles.Codestream(144, 72, 3, 0, comment, table, comment)), ImageFiles.Box("uuid", new byte[20]));

        using var made = ImagePage.Of(file, Stripped);

        made.Image.GetRawBytes().ToArray().Should().Equal(ImageFiles.Jp2(header, ImageFiles.Box("jp2c", ImageFiles.Codestream(144, 72, 3, 0, table))));
        made.Codes.Should().Equal(PdfOperationCode.ImageMetadataStripped);
    }

    [Fact]
    public void Stripping_a_raw_codestream_leaves_out_its_comments()
    {
        var comment = ImageFiles.Segment(0x64, 0, 1, 65);

        using var made = ImagePage.Of(ImageFiles.Codestream(144, 72, 3, 0, comment), Stripped);

        made.Image.GetRawBytes().ToArray().Should().Equal(ImageFiles.Codestream(144, 72, 3));
    }

    [Fact]
    public void Stripping_leaves_out_what_follows_the_end_of_the_codestream()
    {
        var codestream = ImageFiles.Codestream(144, 72, 3);
        byte[] trailed = [.. codestream, .. "a secret"u8, 0xFF, 0xD9];

        using var raw = ImagePage.Of(trailed, Stripped);
        using var boxed = ImagePage.Of(ImageFiles.Jp2([ImageFiles.Colors(16), Meters], ImageFiles.Box("jp2c", trailed)), Stripped);

        raw.Image.GetRawBytes().ToArray().Should().Equal(codestream);
        boxed.Image.GetRawBytes().ToArray().Should().Equal(ImageFiles.Jp2([ImageFiles.Colors(16), Meters], ImageFiles.Box("jp2c", codestream)));
        boxed.Codes.Should().Equal(PdfOperationCode.ImageMetadataStripped);
    }

    [Theory]
    [InlineData(new byte[] { 0xFF, 0x52 }, true)] // Cut before the segment's length.
    [InlineData(new byte[] { 0xFF, 0x52, 0 }, true)] // Within it.
    [InlineData(new byte[] { 0xFF, 0x52, 0, 12, 0, 0 }, true)] // Past it.
    [InlineData(new byte[] { 0xFF, 0x64, 0, 12, 0, 0 }, true)] // In a comment.
    [InlineData(new byte[] { 0xFF, 0x52, 0, 5, 0, 0 }, true)] // By one byte.
    [InlineData(new byte[] { 0xFF, 0x64, 0, 5, 0, 0 }, true)] // A comment too, which stays.
    [InlineData(new byte[] { 0xFF, 0xD9 }, false)] // Not cut: a codestream that ends without a tile.
    [InlineData(new byte[] { 0xFF, 0x30, 0xFF, 0xD9 }, false)] // Nor is a marker without a segment.
    [InlineData(new byte[] { 0xFF, 0x3F, 0xFF, 0x52, 0 }, true)]
    [InlineData(new byte[] { 0xFF, 0x52, 0, 1, 0, 0 }, false)] // A length no segment has is damage, not a cut.
    [InlineData(new byte[] { 0x12, 0x34, 0, 12, 0, 0 }, false)] // So is what is no marker.
    public void Stripping_a_codestream_cut_in_its_main_header_keeps_it_whole_and_says_so(byte[] last, bool reported)
    {
        byte[] cut = [.. ImageFiles.Codestream(144, 72, 3)[..^18], .. last];

        using var made = ImagePage.Of(cut, Stripped);

        made.Image.GetRawBytes().ToArray().Should().Equal(cut);
        made.Codes.Contains(PdfOperationCode.ImageDataTruncated).Should().Be(reported);
    }

    [Fact]
    public void Stripping_reads_no_length_past_the_box_a_codestream_is_cut_in()
    {
        // Three bytes are left of the header, and the box after it begins with the zero that would end a length.
        byte[] cut = [.. ImageFiles.Codestream(144, 72, 3)[..^18], 0xFF, 0x52, 0];

        using var made = ImagePage.Of(ImageFiles.Jp2([ImageFiles.Colors(16)], ImageFiles.Box("jp2c", cut), ImageFiles.Box("free")), Stripped);

        made.Codes.Should().Contain(PdfOperationCode.ImageDataTruncated);
    }

    [Fact]
    public void Stripping_passes_over_markers_without_a_segment_to_the_comment_after_them()
    {
        var file = ImageFiles.Codestream(144, 72, 3, 0, [0xFF, 0x30], [0xFF, 0x3F], ImageFiles.Segment(0x64, 0, 1, 65));

        using var made = ImagePage.Of(file, Stripped);

        made.Image.GetRawBytes().ToArray().Should().Equal(ImageFiles.Codestream(144, 72, 3, 0, [0xFF, 0x30], [0xFF, 0x3F]));
        made.Codes.Should().Contain(PdfOperationCode.ImageMetadataStripped).And.NotContain(PdfOperationCode.ImageDataTruncated);
    }

    [Fact]
    public void Stripping_a_codestream_cut_after_a_comment_leaves_the_comment_out()
    {
        var header = ImageFiles.Codestream(144, 72, 3)[..^18];

        using var made = ImagePage.Of([.. header, .. ImageFiles.Segment(0x64)], Stripped);

        made.Image.GetRawBytes().ToArray().Should().Equal(header);
        made.Codes.Should().Contain(PdfOperationCode.ImageDataTruncated);
    }

    [Fact]
    public void Stripping_takes_no_end_within_the_header_of_a_tile_part_and_passes_one_of_its_header_alone()
    {
        // A length under its header's, which would lead to the code of the last marker, in its fields.
        var within = ImageFiles.Codestream(144, 72, 3);
        (within[^9], within[^8], within[^7]) = (10, 0xFF, 0xD9);
        byte[] bare = [.. ImageFiles.Codestream(144, 72, 3)[..^18], .. ImageFiles.Segment(0x90, 0, 0, 0, 0, 0, 12, 0, 1), 0xFF, 0xD9];

        using var first = ImagePage.Of(within, Stripped);
        using var second = ImagePage.Of([.. bare, 1, 2, 3], Stripped);

        first.Image.GetRawBytes().ToArray().Should().Equal(within);
        second.Image.GetRawBytes().ToArray().Should().Equal(bare);
    }

    /// <summary>Boxes of the header one byte or one field short, which what follows them would complete.</summary>
    public static TheoryData<string, byte[], PdfOperationCode> CutBoxes() => new()
    {
        {
            "a box's header", [.. ImageFiles.Jp2([Meters, [0, 0, 0, 8, .. "col"u8]]), 0x72, 0, 0, 0, .. "jp2c"u8, .. ImageFiles.Codestream(144, 72, 3)],
            PdfOperationCode.ImageColorAssumed
        },
        {
            "a box's extended length", ImageFiles.Jp2([Meters, [0, 0, 0, 1, .. "colr"u8, 0, 0, 0, 0, 0, 0, 1]], ImageFiles.Box("jp2c", ImageFiles.Codestream(144, 72, 3))),
            PdfOperationCode.ImageColorAssumed
        },
        {
            "the brands",
            [.. ImageFiles.Signature, .. ImageFiles.Box("ftyp", [.. "jpx "u8, 0, 0, 0, 0]), .. ImageFiles.Box("jp2 "), .. ImageFiles.Box("jp2h", [.. ImageFiles.Colors(16), .. Meters]), .. ImageFiles.Box("jp2c", ImageFiles.Codestream(144, 72, 3))],
            PdfOperationCode.ImageExtensionsCarried
        },
        {
            "a resolution",
            ImageFiles.Jp2([ImageFiles.Colors(16), ImageFiles.Box("res ", ImageFiles.Box("resc", 0x16, 0x25, 0, 1, 0x16, 0x25, 0, 1, 0))], ImageFiles.Box("jp2c", ImageFiles.Codestream(144, 72, 3))),
            PdfOperationCode.ImageResolutionAssumed
        },
    };

    [Theory]
    [MemberData(nameof(CutBoxes))]
    public void A_box_cut_short_is_not_completed_by_what_follows_it(string what, byte[] file, PdfOperationCode reported)
    {
        using var made = ImagePage.Of(file);

        made.Codes.Should().Contain([reported], what);
    }

    [Fact]
    public void The_channels_of_a_box_end_with_it()
    {
        // Two channels said, one given: the box after it would read as one of opacity.
        byte[][] header = [ImageFiles.Box("cdef", 0, 2, 0, 0, 0, 0, 0, 1), [0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 16], Meters];

        using var made = Made(header);

        made["SMaskInData"].Should().BeNull();
    }

    [Fact]
    public void Stripping_keeps_a_last_tile_part_of_no_length_whose_data_holds_the_code_of_the_last_marker()
    {
        // A packet's marker numbers it, and the number can be the code that ends a codestream.
        byte[] codestream = [.. ImageFiles.Codestream(144, 72, 3)[..^2], 0xFF, 0x91, 0, 4, 0xFF, 0xD9, 1, 2, 0xFF, 0xD9];
        codestream[^17] = 0;

        using var made = ImagePage.Of(codestream, Stripped);

        made.Image.GetRawBytes().ToArray().Should().Equal(codestream);
        made.Report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.ImageMetadataStripped);
    }

    [Fact]
    public void Stripping_goes_from_tile_part_to_tile_part()
    {
        byte[] codestream = [.. ImageFiles.Codestream(144, 72, 3)[..^2], .. ImageFiles.Segment(0x90, 0, 0, 0, 0, 0, 14, 1, 2), 0xFF, 0x93, 0xFF, 0xD9];

        using var made = ImagePage.Of([.. codestream, 1, 2, 3], Stripped);

        made.Image.GetRawBytes().ToArray().Should().Equal(codestream);
    }

    [Theory]
    [InlineData(16, 1, true)] // Cut in its last marker.
    [InlineData(16, 2, true)] // Cut before its last marker.
    [InlineData(16, 4, true)] // Cut in its last tile-part.
    [InlineData(16, 8, true)] // Cut in the header of its last tile-part.
    [InlineData(0, 0, false)] // A last tile-part that leaves its length out.
    [InlineData(0, 6, false)]
    [InlineData(11, 0, false)] // A length no tile-part has.
    [InlineData(15, 0, false)] // One that leads to no marker.
    public void Stripping_a_codestream_cut_short_or_damaged_past_its_header_keeps_all_of_it(int length, int cut, bool truncated)
    {
        var codestream = ImageFiles.Codestream(144, 72, 3);
        codestream[^9] = (byte)length;
        codestream = codestream[..^cut];

        using var made = ImagePage.Of(codestream, Stripped);

        made.Image.GetRawBytes().ToArray().Should().Equal(codestream);
        made.Codes.Contains(PdfOperationCode.ImageDataTruncated).Should().Be(truncated);
    }

    [Theory]
    [InlineData(0x4000)]
    [InlineData(0x8000)]
    public void A_raw_codestream_past_the_baseline_takes_the_device_space_of_its_components_all_the_same(int capabilities)
    {
        using var made = ImagePage.Of(ImageFiles.Codestream(144, 72, 3, capabilities));

        made["ColorSpace"].Should().Be("/DeviceRGB");
        made.Codes.Should().Contain([PdfOperationCode.ImageColorAssumed, PdfOperationCode.ImageExtensionsCarried]);
    }

    [Fact]
    public void Stripping_a_file_that_holds_no_metadata_keeps_its_bytes_and_reports_nothing()
    {
        var file = ImageFiles.Jp2([ImageFiles.Colors(16), Meters], ImageFiles.Box("jp2c", ImageFiles.Codestream(144, 72, 3)));

        using var made = ImagePage.Of(file, Stripped);

        made.Image.GetRawBytes().ToArray().Should().Equal(file);
        made.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void Stripping_leaves_out_what_follows_the_last_box_and_a_whole_copy_keeps_it()
    {
        var file = ImageFiles.Jp2([ImageFiles.Colors(16), Meters], ImageFiles.Box("jp2c", ImageFiles.Codestream(144, 72, 3)));
        byte[] trailed = [.. file, 1, 2, 3];

        using var kept = ImagePage.Of(trailed);
        using var stripped = ImagePage.Of(trailed, Stripped);

        kept.Image.GetRawBytes().ToArray().Should().Equal(trailed);
        stripped.Image.GetRawBytes().ToArray().Should().Equal(file);
    }

    [Fact]
    public void Stripping_a_codestream_whose_header_is_damaged_past_its_size_keeps_the_rest_of_it()
    {
        // A marker of no length, then one longer than the codestream: neither can be told from data.
        var brief = ImageFiles.Codestream(144, 72, 3, 0, [0xFF, 0x64, 0, 1]);
        var overlong = ImageFiles.Codestream(144, 72, 3, 0, [0xFF, 0x64, 0xFF, 0xFF]);

        using var first = ImagePage.Of(brief, Stripped);
        using var second = ImagePage.Of(overlong, Stripped);

        first.Image.GetRawBytes().ToArray().Should().Equal(brief);
        second.Image.GetRawBytes().ToArray().Should().Equal(overlong);
    }

    [Fact]
    public void Stripping_a_file_in_fragments_is_refused()
    {
        var file = ImageFiles.Jp2([ImageFiles.Colors(16)], ImageFiles.Box("ftbl"), ImageFiles.Box("jp2c", ImageFiles.Codestream(144, 72, 3)));

        var analyze = () => new PdfAssembler().Analyze([PdfAssemblyPart.FromImage(() => new MemoryStream(file), Stripped)]);

        analyze.Should().Throw<PdfImageException>().WithMessage("*fragments*").Which.Fault.Should().Be(PdfImageFault.Unsupported);
    }

    private static ImagePage Made(byte[][] header) =>
        ImagePage.Of(ImageFiles.Jp2([ImageFiles.Colors(16), .. header], ImageFiles.Box("jp2c", ImageFiles.Codestream(144, 72, 3))), new PdfImagePageOptions { PageSize = PdfImagePageSize.TrueSize });

    private static void Refused(byte[] file, PdfImageFault fault, string named)
    {
        foreach (var options in (PdfImagePageOptions[])[PdfImagePageOptions.Default, Stripped])
        {
            var analyze = () => new PdfAssembler().Analyze([PdfAssemblyPart.FromImage(() => new MemoryStream(file), options)]);

            analyze.Should().Throw<PdfImageException>().WithMessage($"*{named}*").Which.Fault.Should().Be(fault);
        }
    }
}
