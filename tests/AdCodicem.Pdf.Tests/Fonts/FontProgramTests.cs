using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.IO;
using static AdCodicem.Pdf.Tests.Fonts.FontFile;
using static AdCodicem.Pdf.Tests.Fonts.FontPrograms;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>What <see cref="PdfFontProgram"/> reads of a font's tables, sound, odd and hostile; its characters are <see cref="FontCharacterTests"/>'.</summary>
public class FontProgramTests
{
    [Fact]
    public void A_face_states_what_its_tables_do()
    {
        var (program, diagnostics) = Open(TestFonts.Read(TestFonts.NotoSans));

        var face = program.ReadFace();

        face.Family.Should().Be(PdfFontFamily.Create("Noto Sans"));
        face.FamilyNames.Should().Equal(PdfFontFamily.Create("Noto Sans"));
        (face.StyleName, face.PostScriptName).Should().Be(("Regular", "NotoSans-Regular"));
        (face.Weight, face.Width, face.Slope).Should().Be((PdfFontWeight.Regular, PdfFontWidth.Normal, PdfFontSlope.Upright));
        (face.UnitsPerEm, face.GlyphCount).Should().Be((1000, 3317));
        (face.Ascender, face.Descender, face.LineGap, face.CapHeight, face.XHeight).Should().Be((1069, -293, 0, 714, 536));
        (face.Underline, face.Strikeout).Should().Be((new PdfFontLine(-100, 50), new PdfFontLine(322, 50)));
        (face.ItalicAngle, face.IsMonospaced).Should().Be((0.0, false));
        face.BoundingBox.Should().Be(new PdfRectangle(-621, -389, 2800, 1067));
        face.Permissions.Should().Be(new PdfFontPermissions(PdfFontEmbedding.Installable, AllowsSubsetting: true, AllowsOutlines: true));
        face.Coverage.Count.Should().Be(2840);
        program.AdvanceOf(program.GlyphOf(' ')).Should().Be(260);
        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void Each_member_of_a_collection_is_opened_by_its_index()
    {
        var font = TestFonts.Read(TestFonts.NotoSansCollection);

        PdfFontProgram.CountFaces(PdfFileSource.FromMemory(font)).Should().Be(2);
        var (latin, cyrillic) = (Open(font, 0).Program.ReadFace(), Open(font, 1).Program.ReadFace());

        (latin.Coverage.Covers('é'), latin.Coverage.Covers('Ж')).Should().Be((true, false));
        (cyrillic.Coverage.Covers('é'), cyrillic.Coverage.Covers('Ж')).Should().Be((false, true));
        FluentActions.Invoking(() => Open(font, 2)).Should().Throw<PdfFontFormatException>().WithMessage("*no face 2*");
        FluentActions.Invoking(() => Open(font, -1)).Should().Throw<PdfFontFormatException>();
        FluentActions.Invoking(() => Open(Sound().ToArray(), 1)).Should().Throw<PdfFontFormatException>();
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 0, 1, 0 })]
    [InlineData(new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x37, 0, 0, 0, 0 })]
    [InlineData(new byte[] { 0x77, 0x4F, 0x46, 0x46, 0, 1, 0, 0, 0, 0, 0, 0 })]
    [InlineData(new byte[] { 0x74, 0x74, 0x63, 0x66, 0, 1 })]
    [InlineData(new byte[] { 0x74, 0x74, 0x63, 0x66, 0, 1, 0, 0, 0xFF, 0xFF, 0xFF, 0xFF })]
    [InlineData(new byte[] { 0x74, 0x74, 0x63, 0x66, 0, 1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0 })]
    [InlineData(new byte[] { 0x74, 0x74, 0x63, 0x66, 0, 1, 0, 0, 0, 0, 0, 1, 0xFF, 0xFF, 0xFF, 0xFF })]
    public void A_source_that_holds_no_font_is_refused(byte[] bytes)
    {
        FluentActions.Invoking(() => Open(bytes)).Should().Throw<PdfFontFormatException>();
    }

    [Theory]
    [InlineData(0x00010000)]
    [InlineData(0x00020000)]
    [InlineData(0x74727565)]
    [InlineData(0x74797031)]
    [InlineData(0x4F54544F)]
    public void Every_version_of_an_sfnt_is_read(uint version)
    {
        var (program, diagnostics) = Open(Sound().ToArray(version));

        program.Version.Should().Be(version);
        program.AdvanceOf(7).Should().Be(507);
        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_font_read_from_a_file_reads_as_one_held_in_memory()
    {
        using var source = PdfFileSource.FromFile(TestFonts.PathOf(TestFonts.NotoSansCjk));
        var diagnostics = new PdfDiagnostics();

        var face = PdfFontProgram.Open(source, PdfLimitGuard.Default, diagnostics).ReadFace();

        face.Should().BeEquivalentTo(Open(TestFonts.Read(TestFonts.NotoSansCjk)).Program.ReadFace());
        diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("head", 1000, 100, 1900)]
    [InlineData("hhea", 2048, 100, 0)]
    [InlineData("maxp", 2048, 100, 1900)]
    public void A_font_without_a_table_it_needs_says_so_and_is_read_without(string tag, int unitsPerEm, int glyphs, int ascender)
    {
        var (program, diagnostics) = Open(Sound().Without(tag).ToArray());
        var face = program.ReadFace();

        (face.UnitsPerEm, face.GlyphCount, face.Ascender).Should().Be((unitsPerEm, glyphs, ascender));
        diagnostics.Should().ContainSingle().Which.Should().Match<PdfDiagnostic>(entry =>
            entry.Code == PdfDiagnosticCode.FontProgramTableMissing && entry.Severity == PdfDiagnosticSeverity.Warning && entry.Message.Contains(tag));
    }

    [Theory]
    [InlineData("hmtx")]
    [InlineData("cmap")]
    public void A_table_read_on_first_use_is_missed_only_then(string tag)
    {
        var (program, diagnostics) = Open(Sound().Without(tag).ToArray());
        diagnostics.Should().BeEmpty();

        ReadAll(program);
        ReadAll(program);

        (program.AdvanceOf(3), program.GlyphOf('A')).Should().Be(tag == "hmtx" ? (0, 1) : (503, 0));
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.FontProgramTableMissing);
    }

    [Theory]
    [InlineData("OS/2")]
    [InlineData("post")]
    [InlineData("name")]
    public void A_table_a_font_may_lack_is_not_missed(string tag)
    {
        var (program, diagnostics) = Open(Sound().Without(tag).ToArray());

        var face = program.ReadFace();

        (face.Weight, face.Width, face.Family is null).Should().Be((PdfFontWeight.Regular, PdfFontWidth.Normal, tag == "name"));
        (face.Underline is null, face.Strikeout is null, face.CapHeight).Should().Be((tag == "post", tag == "OS/2", tag == "OS/2" ? null : 1400));
        diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null, 100)]
    [InlineData("loca", 100)]
    [InlineData("hmtx", 0)]
    public void A_font_without_maxp_has_the_glyphs_its_other_tables_have_room_for(string? without, int expected)
    {
        var font = Sound().Without("maxp");

        if (without is not null)
        {
            _ = font.Without("loca").Without(without);
        }

        Open(font.ToArray()).Program.GlyphCount.Should().Be(expected);
    }

    [Theory]
    [InlineData(0, 404, 201)]
    [InlineData(1, 404, 100)]
    [InlineData(1, 1, 0)]
    [InlineData(0, 140_000, 65_535)]
    public void Without_maxp_loca_counts_the_glyphs_by_the_width_of_its_offsets(int longOffsets, int length, int expected)
    {
        var program = Open(Sound().Without("maxp").With("head", Head(longOffsets: longOffsets)).With("loca", new byte[length]).ToArray()).Program;

        (program.GlyphCount, program.HasLongOffsets).Should().Be((expected, longOffsets == 1));
    }

    [Fact]
    public void Units_per_em_of_zero_are_taken_for_a_thousand()
    {
        var (program, diagnostics) = Open(Sound().With("head", Head(unitsPerEm: 0)).ToArray());

        program.UnitsPerEm.Should().Be(1000);
        diagnostics.Should().ContainSingle().Which.Message.Should().Contain("1000");
    }

    [Theory]
    [InlineData(12, 100L)]
    [InlineData(0xFFFFFFFF, 0L)]
    [InlineData(100, 0xFFFFFFFF)]
    public void A_table_that_runs_past_the_font_is_read_as_far_as_it_goes(long offset, long length)
    {
        var font = Sound().ToArray(edit: (tag, place) => tag != "name" ? place : (place.Item1, offset, length == 0 ? 50 : length));
        font = offset == 12 ? font[..(font.Length - 1)] : font;

        var (program, diagnostics) = Open(font);
        var face = program.ReadFace();

        face.GlyphCount.Should().Be(100);
        diagnostics.Select(entry => entry.Code).Should().OnlyContain(code => code == PdfDiagnosticCode.FontProgramTableTruncated || code == PdfDiagnosticCode.FontProgramChecksumMismatch).And.NotBeEmpty();
    }

    [Fact]
    public void Tables_that_overlap_are_each_read()
    {
        // The post table lies inside OS/2: what a font packed by hand may do.
        var os2 = 0L;
        var font = Sound().ToArray(edit: (tag, place) =>
        {
            os2 = tag == "OS/2" ? place.Item2 : os2;
            return tag == "post" ? (place.Item1, os2, 32) : place;
        });

        var (program, diagnostics) = Open(font);

        program.ReadFace().Underline.Should().BeNull();
        program.AdvanceOf(99).Should().Be(599);
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.FontProgramChecksumMismatch);
    }

    [Fact]
    public void A_directory_that_runs_past_the_font_is_read_as_far_as_it_goes()
    {
        var font = Sound().ToArray();
        (font[4], font[5]) = (0xFF, 0xFF);

        var (program, diagnostics) = Open(font);

        // What follows the directory's true end reads as more entries, whose tags are none the library knows.
        program.Tables.Length.Should().Be(10);
        program.AdvanceOf(1).Should().Be(501);
        diagnostics.Should().ContainSingle().Which.Message.Should().StartWith("The font lists 65535 tables, and ends after ");
    }

    [Fact]
    public void The_first_of_two_tables_of_one_tag_is_read()
    {
        // maxp is the last but two of the directory: post, which follows name, takes its tag.
        var font = Sound().With("post", [.. Words(0, 0x5000, 7), .. new byte[26]]).ToArray();
        var place = font.AsSpan().IndexOf("post"u8);
        "maxp"u8.CopyTo(font.AsSpan(place));

        Open(font).Program.GlyphCount.Should().Be(GlyphCount);
    }

    [Fact]
    public void A_wrong_checksum_is_told_once_a_font_and_changes_nothing()
    {
        var (program, diagnostics) = Open(Sound().ToArray(edit: (_, place) => (place.Item1 ^ 1, place.Item2, place.Item3)));

        ReadAll(program);

        program.AdvanceOf(5).Should().Be(505);
        diagnostics.Should().ContainSingle().Which.Should().Match<PdfDiagnostic>(entry =>
            entry.Code == PdfDiagnosticCode.FontProgramChecksumMismatch && entry.Severity == PdfDiagnosticSeverity.Information && entry.Message.Contains("head"));
    }

    [Fact]
    public void The_checksum_of_head_leaves_out_the_adjustment_it_holds()
    {
        var head = Head();
        Longs(0xDEADBEEF).CopyTo(head, 8);

        PdfFontProgram.SumOf(FontTag.Head, head).Should().Be(PdfFontProgram.SumOf(FontTag.Head, Head()));
        PdfFontProgram.SumOf(FontTag.Os2, head).Should().NotBe(PdfFontProgram.SumOf(FontTag.Os2, Head()));
        PdfFontProgram.SumOf(FontTag.Os2, [0, 0, 0, 1, 2]).Should().Be(0x02000001);
    }

    [Theory]
    [InlineData(100, 100, 599)]
    [InlineData(1, 1, 500)]
    [InlineData(40, 40, 539)]
    [InlineData(65535, 100, 599)]
    public void Glyphs_past_the_last_advance_have_it(int metrics, int held, int last)
    {
        var (program, diagnostics) = Open(Sound().With("hhea", Hhea(metrics)).With("hmtx", [.. Enumerable.Range(0, held).SelectMany(glyph => Words(500 + glyph, 0))]).ToArray());

        (program.AdvanceOf(0), program.AdvanceOf(99)).Should().Be((500, last));
        (program.AdvanceOf(100), program.AdvanceOf(-1)).Should().Be((0, 0));
        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_font_that_counts_no_advance_says_so_and_has_none()
    {
        var (program, diagnostics) = Open(Sound().With("hhea", Hhea(0)).ToArray());

        program.AdvanceOf(3).Should().Be(0);
        diagnostics.Should().ContainSingle().Which.Should().Match<PdfDiagnostic>(entry => entry.Code == PdfDiagnosticCode.FontProgramTableTruncated && entry.Message.Contains("hhea"));
    }

    [Fact]
    public void Advances_a_short_hmtx_lacks_read_as_zero()
    {
        var (program, diagnostics) = Open(Sound().With("hmtx", [.. Words(500, 0, 501, 0, 502, 0)]).ToArray());

        (program.AdvanceOf(2), program.AdvanceOf(3), program.AdvanceOf(99)).Should().Be((502, 0, 0));
        diagnostics.Should().ContainSingle().Which.Message.Should().Contain("3 of the 100 advances");
    }

    [Theory]
    [InlineData(0, 1900, -480, 20)]
    [InlineData(0x80, 1500, -500, 90)]
    public void The_line_is_hhea_s_unless_the_font_asks_for_its_typographic_one(int selection, int ascender, int descender, int lineGap)
    {
        var face = Open(Sound().With("OS/2", Os2(selection: selection, typographic: (1500, -500, 90))).ToArray()).Program.ReadFace();

        (face.Ascender, face.Descender, face.LineGap).Should().Be((ascender, descender, lineGap));
    }

    [Fact]
    public void A_line_of_zeros_gives_way_to_the_next()
    {
        (int, int, int) LineOf(int selection, (int, int, int) hhea, (int, int, int) typographic)
        {
            var os2 = Os2(selection: selection, typographic: typographic, windows: (1700, 300));
            var face = Open(Sound().With("OS/2", os2).With("hhea", Hhea(100, hhea.Item1, hhea.Item2, hhea.Item3)).ToArray()).Program.ReadFace();
            return (face.Ascender, face.Descender, face.LineGap);
        }

        LineOf(0x80, (1900, -480, 20), (0, 0, 9)).Should().Be((1900, -480, 20));
        LineOf(0, (0, 0, 9), (1500, -500, 90)).Should().Be((1500, -500, 90));
        LineOf(0, (0, 0, 0), (0, 0, 0)).Should().Be((1700, -300, 0));
    }

    [Theory]
    [InlineData(1, 50)]
    [InlineData(2, 62.5)]
    [InlineData(3, 75)]
    [InlineData(4, 87.5)]
    [InlineData(5, 100)]
    [InlineData(6, 112.5)]
    [InlineData(7, 125)]
    [InlineData(8, 150)]
    [InlineData(9, 200)]
    [InlineData(0, 100)]
    [InlineData(10, 100)]
    public void The_width_class_is_css_s_percentage(int width, double expected)
    {
        Open(Sound().With("OS/2", Os2(width: width)).ToArray()).Program.ReadFace().Width.Value.Should().Be(expected);
    }

    [Theory]
    [InlineData(250, 0, 250)]
    [InlineData(1000, 1, 1000)]
    [InlineData(0, 0, 400)]
    [InlineData(0, 1, 700)]
    [InlineData(1001, 1, 700)]
    public void A_weight_that_is_none_is_the_one_of_the_style_of_head(int weight, int style, int expected)
    {
        Open(Sound().With("OS/2", Os2(weight: weight)).With("head", Head(style: style)).ToArray()).Program.ReadFace().Weight.Value.Should().Be(expected);
    }

    [Theory]
    [InlineData(0x40, 0, PdfFontSlope.Upright)]
    [InlineData(0x01, 0, PdfFontSlope.Italic)]
    [InlineData(0x40, 2, PdfFontSlope.Italic)]
    [InlineData(0x201, 2, PdfFontSlope.Oblique)]
    public void The_slope_is_the_one_of_the_selection_then_of_head(int selection, int style, PdfFontSlope expected)
    {
        Open(Sound().With("OS/2", Os2(selection: selection)).With("head", Head(style: style)).ToArray()).Program.ReadFace().Slope.Should().Be(expected);
    }

    [Theory]
    [InlineData(0, PdfFontEmbedding.Installable, true, true)]
    [InlineData(2, PdfFontEmbedding.Restricted, true, true)]
    [InlineData(4, PdfFontEmbedding.PreviewAndPrint, true, true)]
    [InlineData(8, PdfFontEmbedding.Editable, true, true)]
    [InlineData(0xE, PdfFontEmbedding.Editable, true, true)]
    [InlineData(6, PdfFontEmbedding.PreviewAndPrint, true, true)]
    [InlineData(0x102, PdfFontEmbedding.Restricted, false, true)]
    [InlineData(0x208, PdfFontEmbedding.Editable, true, false)]
    public void The_license_bits_are_the_least_restrictive_the_font_sets(int type, PdfFontEmbedding embedding, bool subsetting, bool outlines)
    {
        Open(Sound().With("OS/2", Os2(type: type)).ToArray()).Program.ReadFace().Permissions.Should().Be(new PdfFontPermissions(embedding, subsetting, outlines));
    }

    [Theory]
    [InlineData(1, null, null)]
    [InlineData(2, 1400, 1000)]
    public void The_heights_of_letters_are_those_os2_has_from_its_second_version(int version, int? capHeight, int? xHeight)
    {
        var face = Open(Sound().With("OS/2", Os2(version)).ToArray()).Program.ReadFace();

        (face.CapHeight, face.XHeight).Should().Be((capHeight, xHeight));
    }

    [Fact]
    public void A_short_os2_reads_as_far_as_it_goes()
    {
        // The first OS/2 tables of a Macintosh stop before the typographic line, and those of version 1 before the heights.
        var face = Open(Sound().With("OS/2", Os2()[..68]).ToArray()).Program.ReadFace();

        (face.CapHeight, face.XHeight, face.Ascender, face.Strikeout?.Position).Should().Be((null, null, 1900, 512));
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    [InlineData(-50, false)]
    public void A_line_without_a_thickness_is_none(int thickness, bool stated)
    {
        var os2 = Os2();
        System.Buffers.Binary.BinaryPrimitives.WriteInt16BigEndian(os2.AsSpan(26), (short)thickness);
        var font = Sound().With("OS/2", os2).With("post", [.. Words(3, 0, 0, 0, 0xFF9C, (ushort)thickness, 0, 0), .. new byte[16]]).ToArray();

        var face = Open(font).Program.ReadFace();

        (face.Underline, face.Strikeout).Should().Be(stated ? (new PdfFontLine(-100, 1), new PdfFontLine(512, 1)) : (null, null));
    }

    [Fact]
    public void The_angle_and_the_pitch_are_post_s()
    {
        var face = Open(Sound().ToArray()).Program.ReadFace();

        (face.ItalicAngle, face.IsMonospaced, face.Underline?.Position).Should().Be((-11.5, true, -100));
    }

    [Theory]
    [InlineData("fvar", "variable")]
    [InlineData("CFF2", "CFF2")]
    [InlineData("", "no outlines")]
    public void What_the_library_does_not_draw_is_told(string tag, string expected)
    {
        var font = Sound();

        if (tag != "fvar")
        {
            _ = font.Without("glyf");
        }

        var (_, diagnostics) = Open((tag.Length > 0 ? font.With(tag, 0, 0) : font).ToArray());

        diagnostics.Should().ContainSingle().Which.Should().Match<PdfDiagnostic>(entry => entry.Code == PdfDiagnosticCode.FontProgramUnsupported && entry.Message.Contains(expected));
    }

    [Fact]
    public void A_font_past_the_guard_is_read_as_far_as_it_goes_and_the_guard_told_once()
    {
        var font = Sound().ToArray();
        var length = font.Length - 100;

        var (program, diagnostics) = OpenWithin(length, font);
        ReadAll(program);

        program.AdvanceOf(99).Should().Be(599);
        diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.LimitFontLength).Which.Message.Should().EndWith("Raise PdfReaderLimits.MaxFontLength to read past it.");
        diagnostics.Should().ContainSingle("a table the guard cuts is no damage of the font's");
        OpenWithin(font.Length, font).Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void What_the_guard_leaves_out_is_never_told_as_the_font_s_damage()
    {
        var font = Sound().ToArray();

        for (var length = 12; length < font.Length; length++)
        {
            var (program, diagnostics) = OpenWithin(length, font);
            ReadAll(program);

            diagnostics.Select(entry => entry.Code).Except([PdfDiagnosticCode.LimitFontLength])
                .Should().BeEmpty($"the font is sound, and {length} of its bytes are read");
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(11)]
    public void A_face_whose_header_is_not_within_the_guard_is_refused_under_its_name(int within)
    {
        var first = Sound().ToArray(start: 20);
        var collection = (byte[])[.. "ttcf"u8, .. Longs(0x10000, 2, 20, 20 + first.Length), .. first, .. Sound().ToArray(start: 20 + first.Length)];
        using var source = PdfFileSource.FromMemory(collection);
        var guard = new PdfLimitGuard(PdfReaderLimits.Default with { MaxFontLength = 20 + first.Length }, throwOnLimit: false);

        PdfFontProgram.Open(source, guard, new PdfDiagnostics()).GlyphOf('A').Should().Be(1);
        guard = new PdfLimitGuard(PdfReaderLimits.Default with { MaxFontLength = 20 + first.Length + within }, throwOnLimit: false);
        FluentActions.Invoking(() => PdfFontProgram.Open(source, guard, new PdfDiagnostics(), face: 1)).Should().Throw<PdfLimitExceededException>()
            .Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxFontLength));
    }

    [Fact]
    public void A_font_whose_glyphs_are_all_blank_has_outlines()
    {
        var (program, diagnostics) = Open(Sound().With("glyf").ToArray());

        program.HasTable(FontTag.Glyf).Should().BeTrue();
        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void No_byte_past_the_guard_is_read()
    {
        var font = Sound().ToArray();
        var advances = font.AsSpan().IndexOf(Words(500, 0, 501, 0));

        var program = OpenWithin(advances + 8, font).Program;

        (program.AdvanceOf(0), program.AdvanceOf(1), program.AdvanceOf(2)).Should().Be((500, 501, 0));
        advances.Should().BePositive();
    }

    [Fact]
    public void A_face_of_twelve_bytes_the_guard_cuts_is_refused_under_its_name()
    {
        byte[] collection = [.. "ttcf"u8, .. Longs(0x10000, 1, 16), .. Longs(0x10000, 0, 0)];

        FluentActions.Invoking(() => OpenWithin(collection.Length - 1, collection)).Should().Throw<PdfLimitExceededException>();
        OpenWithin(collection.Length, collection).Program.GlyphCount.Should().Be(0);
    }

    [Fact]
    public void Faces_are_counted_against_the_bytes_there_are()
    {
        byte[] collection = [.. "ttcf"u8, .. Longs(0x10000, 0xFFFFFFFF, 0, 0, 0), 0, 0, 0];
        using var source = PdfFileSource.FromMemory(collection);

        PdfFontProgram.CountFaces(source).Should().Be(3);
        FluentActions.Invoking(() => PdfFontProgram.Open(source, PdfLimitGuard.Default, new PdfDiagnostics(), face: -1)).Should().Throw<PdfFontFormatException>()
            .WithMessage("The source holds no face -1.");
    }

    [Fact]
    public void A_table_too_short_or_empty_is_told_as_what_it_is()
    {
        Open(Sound().With("maxp", Words(1, 0)).ToArray()).Diagnostics.Should().ContainSingle(entry => entry.Message.StartsWith("The font's maxp table holds 4 bytes of the 6 it needs"));

        var (program, diagnostics) = Open(Sound().With("hmtx").ToArray());
        program.AdvanceOf(1).Should().Be(0);
        diagnostics.Select(entry => entry.Code).Should().Contain(PdfDiagnosticCode.FontProgramTableMissing);
    }

    [Fact]
    public void A_table_the_directory_lists_in_part_is_none()
    {
        // The font ends within the record of glyf, the third, after its offset.
        var font = Sound().ToArray().AsSpan(0, 12 + (2 * 16) + 12).ToArray();

        Open(font).Program.HasTable(FontTag.Glyf).Should().BeFalse();
    }

    [Fact]
    public void A_table_listed_twice_is_the_first()
    {
        var font = Sound().ToArray();
        "cmap"u8.CopyTo(font.AsSpan(font.AsSpan().IndexOf("post"u8)));

        var program = Open(font).Program;

        program.Tables.ToArray().Select(table => table.Tag).Should().OnlyHaveUniqueItems();
        program.GlyphOf('A').Should().Be(1);
    }

    [Fact]
    public void A_table_a_source_ends_before_its_length_refuses_the_font_and_is_neither_its_damage_nor_a_guard_s()
    {
        var font = Sound().ToArray();
        using var source = new CutShortSource(font);
        source.CutAt(font.AsSpan().IndexOf(Words(500, 0, 501, 0)) + 8);
        var diagnostics = new PdfDiagnostics();

        FluentActions.Invoking(() => PdfFontProgram.Open(source, PdfLimitGuard.Default, diagnostics).AdvanceOf(1)).Should().Throw<PdfFontFormatException>().WithMessage("*shorter than when it was opened*");

        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_font_without_a_count_has_no_more_glyphs_than_a_font_can()
    {
        Open(Sound().Without("maxp").Without("loca").With("hmtx", new byte[4 * 70_000]).ToArray()).Program.GlyphCount.Should().Be(65_535);
    }

    [Fact]
    public void A_font_without_hhea_is_told_so_once()
    {
        var (program, diagnostics) = Open(Sound().Without("hhea").ToArray());

        program.AdvanceOf(1).Should().Be(0);
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.FontProgramTableMissing);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(2, true)]
    [InlineData(200, true)]
    [InlineData(202, false)]
    [InlineData(400, true, 1)]
    [InlineData(404, false, 1)]
    public void An_empty_glyf_that_loca_does_not_place_every_glyph_in_is_no_outline(int length, bool isUnsupported, int longOffsets = 0)
    {
        // FontForge writes fonts of bitmaps alone with an empty glyf and a loca of two bytes.
        var font = Sound().With("head", Head(longOffsets: longOffsets)).With("glyf").With("loca", new byte[length]);
        var diagnostics = Open((length == 0 ? font.With("glyf", 0) : font).ToArray()).Diagnostics;

        diagnostics.Any(entry => entry.Code == PdfDiagnosticCode.FontProgramUnsupported).Should().Be(isUnsupported);
    }

    [Fact]
    public void What_is_wrong_with_what_was_read_is_told_of_a_font_the_guard_cuts()
    {
        var cmap = Cmap((3, 1, Segments((65, 90, -64))));
        Longs(0).CopyTo(cmap, 8);
        byte[] font = [.. Sound().With("head", Head(unitsPerEm: 0)).With("cmap", cmap).ToArray(), .. new byte[100]];

        var (program, diagnostics) = OpenWithin(font.Length - 50, font);
        _ = program.GlyphOf('A');

        diagnostics.Select(entry => entry.Message).Should().Contain(message => message.Contains("units per em"))
            .And.Contain(message => message.Contains("places a subtable at 0"));
    }

    [Fact]
    public void A_table_that_runs_past_the_font_and_the_guard_is_the_font_s_damage()
    {
        var font = Sound().ToArray(edit: (tag, place) => tag == "post" ? (place.Item1, place.Item2, 1000) : place);

        var (program, diagnostics) = OpenWithin(font.Length - 1, font);
        _ = program.ReadFace();

        diagnostics.Select(entry => entry.Code).Should().BeEquivalentTo([PdfDiagnosticCode.LimitFontLength, PdfDiagnosticCode.FontProgramTableTruncated]);
    }

    [Fact]
    public void A_font_past_the_guard_is_refused_where_the_guards_throw()
    {
        var font = Sound().ToArray();

        FluentActions.Invoking(() => OpenWithin(font.Length - 1, font, throws: true)).Should().Throw<PdfLimitExceededException>()
            .Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxFontLength));
        OpenWithin(font.Length, font, throws: true).Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_table_said_to_be_gigabytes_long_takes_no_memory_the_font_does_not_hold()
    {
        var font = Sound().ToArray(edit: (tag, place) => tag is "cmap" or "name" or "hmtx" ? (place.Item1, place.Item2, 0xFFFFFFF0) : place);
        using var source = new StrictSource(font);
        var before = GC.GetAllocatedBytesForCurrentThread();

        var program = PdfFontProgram.Open(source, PdfLimitGuard.Default, new PdfDiagnostics());
        ReadAll(program);

        program.AdvanceOf(5).Should().Be(505);
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(1024 * 1024);
    }

    [Fact]
    public void Looking_a_glyph_and_its_advance_up_allocates_nothing()
    {
        var program = Open(TestFonts.Read(TestFonts.NotoSansCjk)).Program;
        var coverage = program.ReadFace().Coverage;
        _ = Look();

        Allocations.Least(Look, out var glyphs).Should().Be(0);
        glyphs.Should().BePositive();

        int Look()
        {
            var found = 0;

            for (var character = 0; character < 0x3000; character++)
            {
                found += coverage.Covers(character) && program.AdvanceOf(program.GlyphOf(character)) + program.GlyphOf(character, 0xE0100) > 0 ? 1 : 0;
            }

            return found;
        }
    }

    /// <summary>A source that lends nothing, as a file does not.</summary>
    private sealed class StrictSource(byte[] bytes) : PdfFileSource
    {
        public override long Length => bytes.Length;

        public override int Read(long offset, Span<byte> buffer)
        {
            var count = (int)Math.Clamp(bytes.Length - offset, 0, buffer.Length);
            bytes.AsSpan((int)offset, count).CopyTo(buffer);
            return count;
        }
    }
}
