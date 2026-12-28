using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Fonts.WebFonts;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>
/// The decoding of WOFF 1.0 and WOFF 2.0, on files made by hand: every transform, collections, and data that lies about its
/// lengths. What other tools make and read is <c>WebFontRefereeTests</c>' matter.
/// </summary>
public class WebFontDecoderTests
{
    private const int MaxLength = 1 << 20;
    private const uint TrueType = 0x00010000;
    private const string Hidden = "ends before the data it announces";

    /// <summary>The <c>glyf</c> table the transform <see cref="FourGlyphs"/> gives: an empty glyph, two simple ones and a composite.</summary>
    private static readonly byte[] Outlines =
    [
        // One contour, its box, its last point, no instructions, three flags, the distances along x, then y.
        0, 1, 0, 0, 0, 3, 0, 6, 0, 5, 0, 2, 0, 0, 0x35, 0x32, 0x07, 6, 1, 5, 2, 0, 0, 0,

        // Its box given, two instructions, four points: the first says the glyph overlaps itself, the others are one flag, repeated twice.
        0, 1, 0, 1, 0, 2, 0, 3, 0, 4, 0, 3, 0, 2, 0xAA, 0xBB, 0x75, 0x3D, 2, 7, 7, 7, 7, 0,

        // A component of each scale, then the instructions.
        0xFF, 0xFF, 0, 5, 0, 6, 0, 7, 0, 8, .. Components, 0, 1, 0xCC, 0, 0, 0,
    ];

    /// <summary>Components placed on words, with one scale; on bytes, with two; with a matrix; and with none, which says instructions follow.</summary>
    private static ReadOnlySpan<byte> Components =>
    [
        0x00, 0x29, 0, 1, 1, 2, 3, 4, 0x40, 0,
        0x00, 0x60, 0, 1, 1, 2, 0x40, 0, 0x40, 0,
        0x00, 0xA0, 0, 1, 1, 2, 0x40, 0, 0, 0, 0, 0, 0x40, 0,
        0x01, 0x00, 0, 2, 9, 9,
    ];

    [Fact]
    public void A_web_font_is_told_by_its_first_bytes()
    {
        WebFontDecoder.IsWebFont("wOFF"u8).Should().BeTrue();
        WebFontDecoder.IsWebFont("wOF2"u8).Should().BeTrue();
        WebFontDecoder.IsWebFont("OTTO"u8).Should().BeFalse();
        WebFontDecoder.IsWebFont("wOF"u8).Should().BeFalse();
    }

    [Fact]
    public void A_woff_file_gives_its_tables_those_compressed_and_those_stored()
    {
        byte[] compressible = [.. Enumerable.Repeat((byte)7, 101)];
        byte[] stored = [1, 2, 3];

        var font = Font(Decode(Woff(("aaaa", compressible, null), ("bbbb", stored, null), ("cccc", [], null))));

        font["aaaa"].Should().Equal(compressible);
        font["bbbb"].Should().Equal(stored);
        font["cccc"].Should().BeEmpty();
    }

    [Fact]
    public void The_header_of_a_font_says_how_to_search_its_directory()
    {
        var bytes = Decode(Woff(("aaaa", [1], null), ("bbbb", [2], null), ("cccc", [3], null))).Value.Should().BeOfType<SfntData>().Which.Bytes.ToArray();

        // Three tables: the largest power of two is two, its log one, and one entry is left past it.
        bytes[..12].Should().Equal(0, 1, 0, 0, 0, 3, 0, 32, 0, 1, 0, 16);
        (bytes.Length % 4).Should().Be(0);
    }

    [Theory]
    [InlineData(1, "has a table that does not decompress to the length it gives")]
    [InlineData(-1, "has a table that does not decompress to the length it gives")]
    [InlineData(-100, "has a table that lies outside it")]
    public void A_woff_table_of_another_length_than_it_gives_is_malformed(int difference, string message)
    {
        byte[] data = [.. Enumerable.Repeat((byte)7, 101)];

        Fault(Woff(("aaaa", data, data.Length + difference))).Should().Be(new WebFontFault(WebFontFaultKind.Malformed, message));
    }

    [Fact]
    public void Woff_tables_outside_the_file_are_malformed()
    {
        var file = Woff(("aaaa", [1, 2, 3, 4], null));

        Fault(file[..^1]).Message.Should().Be("has a table that lies outside it");
        Fault(file[..60]).Message.Should().Be("ends inside its directory");
        Fault(file[..40]).Message.Should().Be("ends before the data it announces");
        Fault(Changed(file, 48, 0xFF)).Message.Should().Be("has a table that lies outside it");
        Fault(Changed(Woff(("aaaa", new byte[50], null)), 64, 0xFF)).Message.Should().Be("has a table that does not decompress to the length it gives");
    }

    [Fact]
    public void A_woff_font_longer_than_the_longest_taken_is_refused_before_its_tables_are_read()
    {
        // The table gives four gigabytes, which nothing is allocated for.
        var before = GC.GetAllocatedBytesForCurrentThread();
        var fault = Fault(Woff(("aaaa", new byte[50], -1)));

        fault.Should().Be(new WebFontFault(WebFontFaultKind.TooLong, "decodes to more than 1 MB"));
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(100_000);
        WebFontDecoder.Decode(Woff(("aaaa", new byte[52], null)), 80).Value.Should().BeOfType<SfntData>("header, entry and table take 80 bytes");
        WebFontDecoder.Decode(Woff(("aaaa", new byte[52], null)), 79).Value.Should().BeOfType<WebFontFault>();

        // The first of two tables does not decompress, which is not found out where the second passes the bound.
        var damaged = Changed(Woff(("aaaa", new byte[52], null), ("bbbb", new byte[52], null)), 84, 0xFF);
        WebFontDecoder.Decode(damaged, 147).Value.Should().BeOfType<WebFontFault>().Which.Kind.Should().Be(WebFontFaultKind.TooLong);
        WebFontDecoder.Decode(damaged, 148).Value.Should().BeOfType<WebFontFault>().Which.Kind.Should().Be(WebFontFaultKind.Malformed);
    }

    [Fact]
    public void A_woff2_file_gives_its_tables_by_known_tags_and_by_others()
    {
        var font = Font(Decode(Woff2(new Table("cmap", [1, 2, 3]), new Table("abcd", [4]), new Table("Sill", [5, 6]))));

        font.Keys.Should().Equal("Sill", "abcd", "cmap");
        font["cmap"].Should().Equal(1, 2, 3);
        font["abcd"].Should().Equal(4);
        font["Sill"].Should().Equal(5, 6);
    }

    [Fact]
    public void The_head_table_is_given_the_checksum_of_the_whole_font()
    {
        var head = Head(false);
        BinaryPrimitives.WriteUInt32BigEndian(head.AsSpan(8), 0xDEADBEEF);

        var bytes = Decode(Woff2(new Table("head", head), new Table("cmap", [1, 2, 3, 4, 5]))).Value.Should().BeOfType<SfntData>().Which.Bytes.Span;

        var sum = 0u;

        for (var i = 0; i < bytes.Length; i += 4)
        {
            sum += BinaryPrimitives.ReadUInt32BigEndian(bytes[i..]);
        }

        sum.Should().Be(0xB1B0AFBA);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_glyphs_of_a_font_are_made_from_their_transform(bool isLong)
    {
        var font = Font(Decode(Woff2(Glyf(FourGlyphs(isLong)), MadeLoca)));

        font["glyf"].Should().Equal(Outlines);
        font["loca"].Should().Equal(Locations(isLong));
    }

    [Theory]
    [InlineData(0, new byte[] { 200 }, 0, -200)]
    [InlineData(1, new byte[] { 200 }, 0, 200)]
    [InlineData(9, new byte[] { 255 }, 0, 1279)]
    [InlineData(10, new byte[] { 3 }, -3, 0)]
    [InlineData(19, new byte[] { 1 }, 1025, 0)]
    [InlineData(20, new byte[] { 0x12 }, -2, -3)]
    [InlineData(22, new byte[] { 0x12 }, -2, 3)]
    [InlineData(83, new byte[] { 0xFF }, 64, 64)]
    [InlineData(84, new byte[] { 0, 0 }, -1, -1)]
    [InlineData(119, new byte[] { 255, 254 }, 768, 767)]
    [InlineData(120, new byte[] { 0x12, 0x34, 0x56 }, -0x123, -0x456)]
    [InlineData(123, new byte[] { 0x12, 0x34, 0x56 }, 0x123, 0x456)]
    [InlineData(124, new byte[] { 0x12, 0x34, 0x56, 0x78 }, -0x1234, -0x5678)]
    [InlineData(127, new byte[] { 0x12, 0x34, 0x56, 0x78 }, 0x1234, 0x5678)]
    public void A_point_is_placed_as_its_flag_says(int flag, byte[] triplet, int x, int y)
    {
        var glyphs = new Glyphs();
        glyphs.Contours.AddRange([0, 1]);
        glyphs.Points.Add(1);
        glyphs.Flags.Add((byte)flag);
        glyphs.Triplets.AddRange([.. triplet, 0]);

        var glyph = Font(Decode(Woff2(Glyf(glyphs), MadeLoca)))["glyf"].AsSpan();

        // The box of one point is that point, and so are the first distances.
        int[] box = [BinaryPrimitives.ReadInt16BigEndian(glyph[2..]), BinaryPrimitives.ReadInt16BigEndian(glyph[4..]), BinaryPrimitives.ReadInt16BigEndian(glyph[6..]), BinaryPrimitives.ReadInt16BigEndian(glyph[8..])];
        box.Should().Equal(x, y, x, y);
        var at = 15;
        Distance(glyph, glyph[14] & 0x02, glyph[14] & 0x10, ref at).Should().Be(x);
        Distance(glyph, glyph[14] & 0x04, glyph[14] & 0x20, ref at).Should().Be(y);

        static int Distance(ReadOnlySpan<byte> glyph, int isByte, int sameOrPositive, ref int at)
        {
            if (isByte != 0)
            {
                return sameOrPositive != 0 ? glyph[at++] : -glyph[at++];
            }

            at += sameOrPositive != 0 ? 0 : 2;
            return sameOrPositive != 0 ? 0 : BinaryPrimitives.ReadInt16BigEndian(glyph[(at - 2)..]);
        }
    }

    [Theory]
    [InlineData(new byte[] { 252 }, 252)]
    [InlineData(new byte[] { 253, 0, 7 }, 7)]
    [InlineData(new byte[] { 253, 3, 232 }, 1000)]
    [InlineData(new byte[] { 255, 47 }, 300)]
    [InlineData(new byte[] { 254, 94 }, 600)]
    [InlineData(new byte[] { 253, 255, 255 }, 65535)]
    public void A_number_takes_one_byte_to_three(byte[] written, int number)
    {
        var glyphs = new Glyphs();
        glyphs.Contours.AddRange([0, 1]);
        glyphs.Points.AddRange(written);
        glyphs.Flags.AddRange(Enumerable.Repeat((byte)1, number));
        glyphs.Triplets.AddRange(Enumerable.Repeat((byte)1, number));
        glyphs.Triplets.Add(0);

        var glyph = Font(Decode(Woff2(Glyf(glyphs), MadeLoca)))["glyf"];

        // The last point, then the flags: one for each 256 points at most, and how many times it is repeated.
        BinaryPrimitives.ReadUInt16BigEndian(glyph.AsSpan(10)).Should().Be((ushort)(number - 1));
        var points = 0;

        for (var at = 14; points < number; at += 2)
        {
            glyph[at].Should().Be(0x3D);
            glyph[at + 1].Should().Be((byte)Math.Min(255, number - points - 1), "a flag is repeated as often as it can be");
            points += 1 + glyph[at + 1];
        }

        points.Should().Be(number);
    }

    [Theory]
    [InlineData(3, new byte[0], new byte[0], new byte[] { 0, 0, 0, 0, 0, 1, 0, 5 })]
    [InlineData(1, new byte[0], new byte[] { 0, 9, 0, 8 }, new byte[] { 0, 0, 0, 0, 0, 9, 0, 8 })]
    [InlineData(2, new byte[] { 0, 7, 0, 6 }, new byte[0], new byte[] { 0, 7, 0, 6, 0, 1, 0, 5 })]
    public void The_side_bearings_left_out_are_what_the_boxes_start_at(int flags, byte[] proportional, byte[] monospaced, byte[] bearings)
    {
        var metrics = new Table("hmtx", [(byte)flags, 1, 0xF4, 2, 0x58, .. proportional, .. monospaced], Transformed: true);
        byte[] expected = [1, 0xF4, .. bearings[..2], 2, 0x58, .. bearings[2..]];

        foreach (var isLong in (bool[])[false, true])
        {
            Table[] others = [new("head", Head(isLong)), new("hhea", Hhea(2)), metrics, new("maxp", Maxp(4))];

            Font(Decode(Woff2([Glyf(FourGlyphs(isLong)), MadeLoca, .. others])))["hmtx"].Should().Equal(expected);
            Font(Decode(Woff2([new("glyf", Outlines), new("loca", Locations(isLong)), .. others])))["hmtx"].Should().Equal(expected);
        }
    }

    [Theory]
    [InlineData(0x00010000, 0)]
    [InlineData(0x00020000, 12)]
    public void The_fonts_of_a_collection_share_its_tables(uint version, int signature)
    {
        // Two fonts of a cmap each, and one glyf and loca.
        var bytes = Decode(Woff2File(
            FontTag.Collection,
            [new("cmap", [1]), Glyf(FourGlyphs(false)), MadeLoca, new("cmap", [2])],
            [.. Number(version), 2, 3, .. Number(TrueType), 0, 1, 2, 3, .. "OTTO"u8, 3, 1, 2])).Value.Should().BeOfType<SfntData>().Which.Bytes.ToArray();

        bytes[..4].Should().Equal([.. "ttcf"u8]);
        BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(4)).Should().Be(version);
        BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(8)).Should().Be(2);
        var first = (int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(12));
        var second = (int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16));
        first.Should().Be(20 + signature);
        bytes[20..first].Should().AllBeEquivalentTo((byte)0);
        bytes[second..(second + 4)].Should().Equal([.. "OTTO"u8]);
        Tables(bytes, first)["cmap"].Should().Equal(1);
        Tables(bytes, second)["cmap"].Should().Equal(2);
        Tables(bytes, first)["glyf"].Should().Equal(Outlines);
        bytes[(first + 28)..(first + 60)].Should().Equal(bytes[(second + 28)..(second + 60)], "both directories name the same glyf and loca");
    }

    [Fact]
    public void What_a_woff2_file_says_wrong_of_itself_is_malformed()
    {
        byte[] file = Woff2(new Table("cmap", [1, 2, 3]));

        Fault(file[..^1]).Message.Should().Be(Hidden);
        Fault(file[..30]).Message.Should().Be(Hidden);
        Fault(file[..49]).Message.Should().Be("ends inside its directory");
        Fault(Changed(file, 49, 0x80)).Message.Should().Be("holds a length that is not written as one", "a length has no leading zeros");
        Fault(Changed(file, 49, 4)).Message.Should().Be("does not decompress to the length its tables give");
        Fault(Changed(file, 49, 2)).Message.Should().Be("does not decompress to the length its tables give");
        Fault(Changed(file, 48, 0x40)).Message.Should().Be("has a table under a transform that does not exist");
        Fault(Changed(file, 48, 0x4A)).Message.Should().Be("has a table under a transform that does not exist");
        Fault(Changed(file, 48, 0x83)).Message.Should().Be("has a table under a transform that does not exist");
        Fault(Woff2(new Table("cmap", [1]), new Table("cmap", [2]))).Message.Should().Be("has two tables of one name");
        Fault(Woff2(new Table("loca", [1], Transformed: true))).Message.Should().Be("gives data to a loca table it says is made from glyf");
        Fault([.. file[..49], 0xFF, 0xFF, 0xFF, 0xFF, 0x7F]).Message.Should().Be("holds a length that is not written as one", "it takes more than 32 bits");
        Fault([.. file[..49], 0x90, 0x80, 0x80, 0x80, 3, .. file[50..]]).Message.Should().Be("holds a length that is not written as one", "it takes one bit more than 32");
        Fault([.. file[..49], 0x81, 0x80, 0x80, 0x80, 0x80]).Message.Should().Be("holds a length that is not written as one", "it does not end with its fifth byte, the last of the file");
    }

    [Fact]
    public void Glyf_and_loca_are_under_a_transform_together()
    {
        const string Alone = "has one of the glyf and loca tables under a transform that is of both";
        var glyphs = Glyf(FourGlyphs(false));

        Fault(Woff2(glyphs)).Message.Should().Be(Alone);
        Fault(Woff2(MadeLoca)).Message.Should().Be(Alone);
        Fault(Woff2(glyphs, new Table("loca", [0, 0]))).Message.Should().Be(Alone);
        Fault(Woff2(new Table("glyf", [0]), MadeLoca)).Message.Should().Be(Alone);

        // Two fonts of one loca, each with a glyf of its own.
        Fault(Woff2File(FontTag.Collection, [glyphs, MadeLoca, glyphs], [0, 1, 0, 0, 2, 2, .. Number(TrueType), 0, 1, 2, .. Number(TrueType), 1, 2]))
            .Message.Should().Be(Alone);

        // Two fonts of one glyf, each with a loca of its own, which one transform does not give.
        Fault(Woff2File(FontTag.Collection, [glyphs, MadeLoca, MadeLoca], [0, 1, 0, 0, 2, 2, .. Number(TrueType), 0, 1, 2, .. Number(TrueType), 0, 2]))
            .Message.Should().Be(Alone);
    }

    [Fact]
    public void A_collection_that_says_wrong_what_it_holds_is_malformed()
    {
        Collection([0, 1, 0, 0, 1, 1, .. Number(TrueType), 1]).Should().Be("has a font of a table that is not there");
        Collection([0, 1, 0, 0, 253, 0xFF, 0xFF, 1]).Should().Be("ends inside its directory of fonts");
        Collection([0, 1, 0, 0, 1, 253, 0xFF, 0xFF, .. Number(TrueType), 0]).Should().Be("ends inside its directory of fonts");

        static string Collection(byte[] directory) => Fault(Woff2File(FontTag.Collection, [new("cmap", [1])], directory)).Message;
    }

    [Fact]
    public void A_glyph_that_asks_for_more_than_its_streams_hold_is_malformed()
    {
        Broken(glyphs => glyphs.Count = 5).Should().Be(Hidden, "it has more glyphs than counts of contours");
        Broken(glyphs => glyphs.Points.Clear()).Should().Be(Hidden);
        Broken(glyphs => glyphs.Points[0] = 200).Should().Be(Hidden, "it has more points than there are flags");
        Broken(glyphs => glyphs.Points[0] = 253).Should().Be(Hidden);
        Broken(glyphs => glyphs.Triplets.Clear()).Should().Be(Hidden);
        Broken(glyphs => glyphs.Composites.RemoveAt(glyphs.Composites.Count - 1)).Should().Be(Hidden);
        Broken(glyphs => glyphs.Composites[^5] = 0x20).Should().Be(Hidden, "it says a component follows the last");
        Broken(glyphs => glyphs.Boxes.RemoveAt(glyphs.Boxes.Count - 1)).Should().Be(Hidden);
        Broken(glyphs => glyphs.Boxes.RemoveRange(3, glyphs.Boxes.Count - 3)).Should().Be(Hidden);
        Broken(glyphs => glyphs.Instructions.RemoveAt(2)).Should().Be(Hidden);
        Broken(glyphs => glyphs.Boxes[0] = 0b1011_0000).Should().Be("has a box for an empty glyph");
        Broken(glyphs => glyphs.Boxes[0] = 0b0010_0000).Should().Be("has a composite glyph without a box");
        Broken(glyphs => glyphs.Contours[3] = 200).Should().Be(Hidden, "it has more contours than counts of points");
        Broken(glyphs => glyphs.Overlaps = []).Should().Be(Hidden);
        Broken(glyphs => (glyphs.Count, glyphs.Overlaps) = (64, [0, 0])).Should().Be(Hidden, "the table is 128 bytes long, two for each glyph");
        Broken(glyphs => (glyphs.Count, glyphs.Overlaps) = (65, [0, 0])).Should().Be("has a transformed glyf table shorter than its glyphs ask for");
        Broken(glyphs => glyphs.Count = 40_000).Should().Be("has a transformed glyf table shorter than its glyphs ask for");
        Broken(glyphs =>
        {
            glyphs.Contours[3] = 2;
            glyphs.Points.InsertRange(0, [253, 0xFF, 0xFF, 1]);
        }).Should().Be("has a glyph of more points than a font can have");
        Fault(Woff2(new Table("glyf", FourGlyphs(false).ToArray()[..35], Transformed: true), MadeLoca)).Message.Should().Be(Hidden);

        static string Broken(Action<Glyphs> change)
        {
            var glyphs = FourGlyphs(false);
            change(glyphs);
            return Fault(Woff2(Glyf(glyphs), MadeLoca)).Message;
        }
    }

    [Fact]
    public void More_glyph_data_than_a_short_loca_can_locate_is_malformed()
    {
        // A composite glyph of many components: 131,072 bytes and more, whose half does not fit in 16 bits.
        Fault(Woff2(Glyf(Composite(22_000, isLong: false)), MadeLoca)).Message.Should().Be("has more glyph data than its loca table can locate");
        Font(Decode(Woff2(Glyf(Composite(22_000, isLong: true)), MadeLoca)))["loca"].Should().Equal(0, 0, 0, 0, 0, 2, 0x03, 0xAC);
        Font(Decode(Woff2(Glyf(Composite(21_843, isLong: false)), MadeLoca)))["loca"].Should().Equal(0, 0, 0xFF, 0xFE);

        // 131,072 bytes, whose half is the first number that does not fit.
        Fault(Woff2(Glyf(Composite(21_843, isLong: false, lastOnWords: true)), MadeLoca)).Message.Should().Be("has more glyph data than its loca table can locate");

        static Glyphs Composite(int components, bool isLong, bool lastOnWords = false)
        {
            var glyphs = new Glyphs { Long = isLong };
            glyphs.Contours.AddRange([0xFF, 0xFF]);
            glyphs.Boxes.AddRange([0x80, 0, 0, 0, .. new byte[8]]);

            for (var i = 1; i <= components; i++)
            {
                glyphs.Composites.AddRange([0, (byte)(i < components ? 0x20 : lastOnWords ? 1 : 0), 0, 0, 0, 0]);
            }

            glyphs.Composites.AddRange(lastOnWords ? [0, 0] : []);

            return glyphs;
        }
    }

    [Fact]
    public void An_hmtx_transform_that_lacks_what_it_is_made_from_is_malformed()
    {
        const string Lacking = "lacks a table that its hmtx table is made from";
        const string Wrong = "has an hmtx table under a transform that does not follow its format";
        Table[] sound = [Glyf(FourGlyphs(false)), new("head", Head(false)), new("hhea", Hhea(2)), Hmtx(3), MadeLoca, new("maxp", Maxp(4))];

        Decode(Woff2(sound)).Value.Should().BeOfType<SfntData>();
        Fault(Woff2(Without("maxp"))).Message.Should().Be(Lacking);
        Fault(Woff2(Without("hhea"))).Message.Should().Be(Lacking);
        Fault(Woff2(Without("head"))).Message.Should().Be(Lacking);
        Fault(Woff2(Without("glyf", "loca"))).Message.Should().Be(Lacking);
        Fault(Woff2([.. Without("glyf", "loca"), new("glyf", Outlines)])).Message.Should().Be(Lacking);
        Fault(Woff2([.. Without("glyf", "loca"), new("loca", Locations(false))])).Message.Should().Be(Lacking);
        Fault(Woff2([.. Without("maxp"), new("maxp", Maxp(4)[..5])])).Message.Should().Be(Lacking);
        Fault(Woff2([.. Without("hhea"), new("hhea", Hhea(0))])).Message.Should().Be(Wrong);
        Fault(Woff2([.. Without("hhea"), new("hhea", Hhea(5))])).Message.Should().Be(Wrong);
        Fault(Woff2([.. Without("hmtx"), Hmtx(0)])).Message.Should().Be(Wrong);
        Fault(Woff2([.. Without("hmtx"), Hmtx(4)])).Message.Should().Be(Wrong);
        Fault(Woff2([.. Without("hmtx"), Hmtx(1)])).Message.Should().Be(Hidden);
        Fault(Woff2([.. Without("maxp"), new("maxp", Maxp(5))])).Message.Should().Be("has a loca table shorter than its glyphs ask for");
        Fault(Woff2([.. Without("glyf", "loca"), new("glyf", Outlines[..29]), new("loca", Locations(false))]))
            .Message.Should().Be("has a glyph that lies outside its glyf table");

        // The last glyph, a header and no more.
        Table[] headers = [.. Without("glyf", "loca"), new("loca", [0, 0, 0, 0, 0, 0, 0, 0, 0, 5])];
        Font(Decode(Woff2([.. headers, new("glyf", [0, 0, 0, 7, 0, 0, 0, 0, 0, 0])])))["hmtx"].Should().Equal(1, 0xF4, 0, 0, 2, 0x58, 0, 0, 0, 0, 0, 7);
        Fault(Woff2([.. headers, new("glyf", [0, 0, 0, 7, 0, 0, 0, 0, 0])])).Message.Should().Be("has a glyph that lies outside its glyf table");

        Table[] Without(params string[] tags) => [.. sound.Where(table => !tags.Contains(table.Tag))];

        static Table Hmtx(byte flags) => new("hmtx", [flags, 1, 0xF4, 2, 0x58], Transformed: true);
    }

    [Fact]
    public void A_font_may_have_an_advance_for_each_of_its_glyphs()
    {
        Table[] tables = [Glyf(FourGlyphs(false)), new("head", Head(false)), new("hhea", Hhea(4)), new("hmtx", [3, 0, 1, 0, 2, 0, 3, 0, 4], Transformed: true), MadeLoca, new("maxp", Maxp(4))];

        Font(Decode(Woff2(tables)))["hmtx"].Should().Equal(0, 1, 0, 0, 0, 2, 0, 0, 0, 3, 0, 1, 0, 4, 0, 5);
    }

    [Fact]
    public void Glyphs_that_fill_the_memory_rented_have_the_place_after_the_last()
    {
        var glyphs = new Glyphs { Boxes = { 0, 0, 0, 0 } };
        glyphs.Contours.AddRange(new byte[32]);

        Font(Decode(Woff2(Glyf(glyphs), MadeLoca)))["loca"].Should().Equal(new byte[34]);
    }

    [Fact]
    public void A_head_too_short_for_the_checksum_of_the_file_leaves_the_table_after_it_as_it_is()
    {
        Font(Decode(Woff2(new("head", new byte[8]), new("hhea", [1, 2, 3, 4]))))["hhea"].Should().Equal(1, 2, 3, 4);
    }

    [Fact]
    public void A_directory_may_be_as_long_as_the_file_lets_it()
    {
        // One byte of Brotli, an empty stream, is left past the one table, and past the one font of no table.
        byte[] table = [.. "wOF2"u8, .. Number(TrueType), .. new byte[4], 0, 1, .. new byte[6], .. Number(1), .. new byte[24], 8, 0];
        Font(Decode([.. table, 6]))["cvt "].Should().BeEmpty();

        byte[] collection = [.. table[..4], .. Number(FontTag.Collection), .. table[8..], 0, 1, 0, 0];
        Decode([.. collection, 1, 0, .. Number(TrueType), 6]).Value.Should().BeOfType<SfntData>().Which.Bytes.Length.Should().Be(28);
        Fault([.. collection, 2, 0, .. Number(TrueType), 6]).Message.Should().Be("ends inside its directory of fonts");
        Fault([.. collection, 1, 2, .. Number(TrueType), 0, 0]).Message.Should().Be(Hidden, "its list is whole, its data is not");
        Fault([.. collection, 1, 3, .. Number(TrueType), 0, 0]).Message.Should().Be("ends inside its directory of fonts");
    }

    [Theory]
    [InlineData(200, 0)]
    [InlineData(60, 41)]
    public void The_stored_lengths_are_summed_against_the_longest_taken_as_the_directory_is_read(byte first, byte second)
    {
        // A table past the bound is refused before the next entry, whose transform does not exist, is read.
        byte[] entries = [8, .. first < 128 ? [first] : new byte[] { 0x81, (byte)(first - 128) }, 9, second, 0x40, 0];
        byte[] file = [.. "wOF2"u8, .. Number(TrueType), .. new byte[4], 0, 3, .. new byte[34], .. entries, 0];

        WebFontDecoder.Decode(file, 100).Value.Should().BeOfType<WebFontFault>().Which.Kind.Should().Be(WebFontFaultKind.TooLong);
        WebFontDecoder.Decode(file, first + second).Value.Should().BeOfType<WebFontFault>().Which.Kind.Should().Be(WebFontFaultKind.Malformed);
        WebFontDecoder.Decode(file, first + second - 1).Value.Should().BeOfType<WebFontFault>().Which.Kind.Should().Be(WebFontFaultKind.TooLong);
    }

    [Fact]
    public void A_woff2_font_that_gives_itself_gigabytes_is_refused_before_anything_is_allocated()
    {
        var file = Woff2(new Table("cmap", [1]));
        byte[] huge = [.. file[..49], 0x8F, 0xFF, 0xFF, 0xFF, 0x7F, .. file[50..]];
        var before = GC.GetAllocatedBytesForCurrentThread();
        var fault = Fault(huge);

        fault.Should().Be(new WebFontFault(WebFontFaultKind.TooLong, "decodes to more than 1 MB"));
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(100_000);
    }

    [Fact]
    public void A_collection_whose_directories_pass_the_longest_taken_is_refused_before_its_lists_are_kept()
    {
        // Two fonts of 300 tables each: 12 + 300 × 16 bytes of directory a font, for a byte an index. 300 is 255, then 47.
        byte[] font = [255, 47, .. Number(TrueType), .. new byte[300]];
        var file = Woff2File(FontTag.Collection, [new("cmap", [1])], [0, 1, 0, 0, 2, .. font, .. font]);

        WebFontDecoder.Decode(file, 9_623).Value.Should().BeOfType<WebFontFault>().Which.Kind.Should().Be(WebFontFaultKind.TooLong);
        WebFontDecoder.Decode(file, 9_624).Value.Should().Be(new WebFontFault(WebFontFaultKind.TooLong, "decodes to more than 9624 bytes"), "the collection's own header is counted later");
        WebFontDecoder.Decode(file, 20_000).Value.Should().Be(new WebFontFault(WebFontFaultKind.Malformed, "has two tables of one name"));

        // The second list names a table that is not there, which only a list that is read says.
        font[^1] = 1;
        file = Woff2File(FontTag.Collection, [new("cmap", [1])], [0, 1, 0, 0, 2, .. font[..^1], 0, .. font]);
        WebFontDecoder.Decode(file, 9_623).Value.Should().BeOfType<WebFontFault>().Which.Kind.Should().Be(WebFontFaultKind.TooLong);
        WebFontDecoder.Decode(file, 9_624).Value.Should().BeOfType<WebFontFault>().Which.Kind.Should().Be(WebFontFaultKind.Malformed);
    }

    [Fact]
    public void Memory_used_before_leaves_nothing_in_a_font()
    {
        byte[] file = Woff2File(FontTag.Collection, [new("cmap", [1])], [0, 2, 0, 0, 1, 1, .. Number(TrueType), 0]);
        var expected = Decode(file).Value.Should().BeOfType<SfntData>().Which.Bytes.ToArray();
        expected[16..28].Should().AllBeEquivalentTo((byte)0, "the collection says it has no signature");

        var rented = ArrayPool<byte>.Shared.Rent(4096);
        rented.AsSpan().Fill(0xFF);
        ArrayPool<byte>.Shared.Return(rented);

        Decode(file).Value.Should().BeOfType<SfntData>().Which.Bytes.ToArray().Should().Equal(expected);
    }

    [Fact]
    public void A_woff2_font_whose_glyphs_grow_past_the_longest_taken_is_refused()
    {
        var file = Woff2(Glyf(FourGlyphs(false)), MadeLoca);
        var length = Decode(file).Value.Should().BeOfType<SfntData>().Which.Bytes.Length;

        WebFontDecoder.Decode(file, length).Value.Should().BeOfType<SfntData>();
        WebFontDecoder.Decode(file, length - 1).Value.Should().BeOfType<WebFontFault>().Which.Kind.Should().Be(WebFontFaultKind.TooLong);
    }

    [Fact]
    public void A_runtime_without_brotli_does_not_decode_woff2()
    {
        WebFontDecoder.Decode(Woff2(new Table("cmap", [1])), MaxLength, (_, _) => throw new PlatformNotSupportedException()).Value
            .Should().Be(new WebFontFault(WebFontFaultKind.Unsupported, "is compressed by Brotli, which this runtime does not have"));
    }

    [Fact]
    public void Damaged_files_end_in_a_font_or_a_fault()
    {
        // The compression is replaced by a copy, so that a changed byte reaches the transforms.
        Table[] tables = [Glyf(FourGlyphs(false)), MadeLoca, new("head", Head(false)), new("hhea", Hhea(2)), new("hmtx", [3, 1, 0xF4, 2, 0x58], Transformed: true), new("maxp", Maxp(4))];
        byte[][] files =
        [
            Woff2File(TrueType, tables, [], compress: false),
            Woff2File(FontTag.Collection, tables, [0, 1, 0, 0, 2, 6, .. Number(TrueType), 0, 1, 2, 3, 4, 5, 2, .. Number(TrueType), 0, 1], compress: false),
            Woff(("glyf", new byte[300], null), ("loca", [1, 2, 3], null)),
        ];
        var random = new Random(1248);
        var decoded = 0;

        for (var i = 0; i < 60_000; i++)
        {
            byte[] file = [.. files[random.Next(files.Length)]];

            for (var edits = random.Next(1, 5); edits > 0; edits--)
            {
                file[random.Next(4, file.Length)] = (byte)(random.Next(3) == 0 ? 0xFF : random.Next(256));
            }

            file = file[..(random.Next(5) == 0 ? random.Next(4, file.Length) : file.Length)];
            decoded += WebFontDecoder.Decode(file, MaxLength, Copy) is SfntData ? 1 : 0;
        }

        decoded.Should().BeInRange(1, 59_999);

        static bool Copy(ReadOnlySpan<byte> source, Span<byte> destination) => source.Length >= destination.Length && source[..destination.Length].TryCopyTo(destination);
    }

    private static Table MadeLoca => new("loca", [], Transformed: true);

    private static WebFontDecoding Decode(byte[] file) => WebFontDecoder.Decode(file, MaxLength);

    private static WebFontFault Fault(byte[] file) => Decode(file).Value.Should().BeOfType<WebFontFault>().Which;

    /// <summary>The transform of <see cref="Outlines"/>.</summary>
    private static Glyphs FourGlyphs(bool isLong)
    {
        var glyphs = new Glyphs { Long = isLong, Overlaps = [0b0010_0000] };
        glyphs.Contours.AddRange([0, 0, 0, 1, 0, 1, 0xFF, 0xFF]);

        // A point 5 up, one 6 to the right and off the curve, one 1 to the left and 2 down; then four points 7 up.
        glyphs.Points.AddRange([3, 4]);
        glyphs.Flags.AddRange([1, 0x80 | 11, 20, 1, 1, 1, 1]);
        glyphs.Triplets.AddRange([5, 6, 0x01, 0, 7, 7, 7, 7, 2, 1]);
        glyphs.Boxes.AddRange([0b0011_0000, 0, 0, 0, 0, 1, 0, 2, 0, 3, 0, 4, 0, 5, 0, 6, 0, 7, 0, 8]);
        glyphs.Composites.AddRange(Components);
        glyphs.Instructions.AddRange([0xAA, 0xBB, 0xCC]);
        return glyphs;
    }

    private static byte[] Locations(bool isLong) => isLong
        ? [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 24, 0, 0, 0, 48, 0, 0, 0, 104]
        : [0, 0, 0, 0, 0, 12, 0, 24, 0, 52];

    private static Table Glyf(Glyphs glyphs) => new("glyf", glyphs.ToArray(), Transformed: true);

    private static byte[] Head(bool isLong) => [.. new byte[51], (byte)(isLong ? 1 : 0), 0, 0];

    private static byte[] Hhea(byte metrics) => [.. new byte[35], metrics];

    private static byte[] Maxp(byte glyphs) => [0, 1, 0, 0, 0, glyphs];

    private static byte[] Number(uint value)
    {
        var bytes = new byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        return bytes;
    }

    private static byte[] Changed(byte[] file, int at, byte value)
    {
        byte[] changed = [.. file];
        changed[at] = value;
        return changed;
    }

    private static Dictionary<string, byte[]> Font(WebFontDecoding decoding) => Tables(decoding.Value.Should().BeOfType<SfntData>().Which.Bytes.ToArray(), 0);

    private static Dictionary<string, byte[]> Tables(byte[] file, int at)
    {
        var tables = new Dictionary<string, byte[]>(StringComparer.Ordinal);

        for (var i = 0; i < BinaryPrimitives.ReadUInt16BigEndian(file.AsSpan(at + 4)); i++)
        {
            var entry = file.AsSpan(at + 12 + (16 * i), 16);
            var offset = (int)BinaryPrimitives.ReadUInt32BigEndian(entry[8..]);
            (offset % 4).Should().Be(0);
            tables.Add(Encoding.ASCII.GetString(entry[..4]), file[offset..(offset + (int)BinaryPrimitives.ReadUInt32BigEndian(entry[12..]))]);
        }

        return tables;
    }

    /// <summary>Writes a WOFF 1.0 file, a table stored where zlib does not shorten it, with the length each gives, or its own.</summary>
    internal static byte[] Woff(params (string Tag, byte[] Data, int? Length)[] tables)
    {
        var body = new List<byte>();
        List<byte> file = [.. "wOFF"u8, .. Number(TrueType), .. new byte[4], 0, (byte)tables.Length, .. new byte[30]];

        foreach (var (tag, data, length) in tables)
        {
            using var compressed = new MemoryStream();

            using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            {
                zlib.Write(data);
            }

            var stored = compressed.Length < data.Length ? compressed.ToArray() : data;
            file.AddRange([.. Encoding.ASCII.GetBytes(tag), .. Number((uint)(44 + (20 * tables.Length) + body.Count)), .. Number((uint)stored.Length), .. Number((uint)(length ?? data.Length)), .. new byte[4]]);
            body.AddRange(stored);
        }

        return [.. file, .. body];
    }

    private static byte[] Woff2(params Table[] tables) => Woff2File(TrueType, tables, []);

    /// <summary>Writes a WOFF 2.0 file whose directory is followed by <paramref name="collection"/>.</summary>
    private static byte[] Woff2File(uint flavor, Table[] tables, byte[] collection, bool compress = true)
    {
        string[] known = ["cmap", "head", "hhea", "hmtx", "maxp", "name", "OS/2", "post", "cvt ", "fpgm", "glyf", "loca"];
        var directory = new List<byte>();
        byte[] data = [.. tables.SelectMany(table => table.Data)];

        foreach (var (tag, bytes, transformed) in tables)
        {
            var index = tag == "Sill" ? 62 : Array.IndexOf(known, tag);
            var version = tag is "glyf" or "loca" ? (transformed ? 0 : 3) : transformed ? 1 : 0;
            directory.Add((byte)((version << 6) | (index < 0 ? 63 : index)));
            directory.AddRange(index < 0 ? Encoding.ASCII.GetBytes(tag) : []);
            directory.AddRange(Length(bytes.Length));
            directory.AddRange(transformed ? Length(bytes.Length) : []);
        }

        var stream = data;

        if (compress)
        {
            stream = new byte[BrotliEncoder.GetMaxCompressedLength(data.Length)];
            BrotliEncoder.TryCompress(data, stream, out var written).Should().BeTrue();
            stream = stream[..written];
        }

        return
        [
            .. "wOF2"u8, .. Number(flavor), .. new byte[4], 0, (byte)tables.Length, .. new byte[6], .. Number((uint)stream.Length), .. new byte[24],
            .. directory, .. collection, .. stream,
        ];

        static byte[] Length(int length)
        {
            var bytes = new List<byte> { (byte)(length & 0x7F) };

            for (length >>= 7; length > 0; length >>= 7)
            {
                bytes.Insert(0, (byte)(0x80 | (length & 0x7F)));
            }

            return [.. bytes];
        }
    }

    private sealed record Table(string Tag, byte[] Data, bool Transformed = false);

    /// <summary>The streams of a transformed <c>glyf</c> table.</summary>
    private sealed class Glyphs
    {
        public List<byte> Contours { get; } = [];

        public List<byte> Points { get; } = [];

        public List<byte> Flags { get; } = [];

        public List<byte> Triplets { get; } = [];

        public List<byte> Composites { get; } = [];

        /// <summary>Gets the bitmap, four bytes for each 32 glyphs, then the boxes.</summary>
        public List<byte> Boxes { get; } = [];

        public List<byte> Instructions { get; } = [];

        /// <summary>Gets or sets the bitmap of the glyphs that overlap themselves, or null for a table without one.</summary>
        public byte[]? Overlaps { get; set; }

        /// <summary>Gets or sets how many glyphs the table says it has, or null for as many as <see cref="Contours"/>.</summary>
        public int? Count { get; set; }

        public bool Long { get; init; }

        public byte[] ToArray()
        {
            var count = Count ?? Contours.Count / 2;
            List<byte>[] streams = [Contours, Points, Flags, Triplets, Composites, Boxes.Count > 0 ? Boxes : [0, 0, 0, 0], Instructions];
            return
            [
                0, 0, 0, (byte)(Overlaps is null ? 0 : 1), (byte)(count >> 8), (byte)count, 0, (byte)(Long ? 1 : 0),
                .. streams.SelectMany(stream => Number((uint)stream.Count)), .. streams.SelectMany(stream => stream), .. Overlaps ?? [],
            ];
        }
    }
}
