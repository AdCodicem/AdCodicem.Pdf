using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Fonts;
using static AdCodicem.Pdf.Tests.Fonts.FontFile;
using static AdCodicem.Pdf.Tests.Fonts.FontPrograms;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>The names a face's <c>name</c> table gives it.</summary>
public class FontNameTests
{
    private const int Family = 1;
    private const int Style = 2;
    private const int PostScript = 6;
    private const int TypographicFamily = 16;
    private const int TypographicStyle = 17;

    [Fact]
    public void The_typographic_names_come_before_those_of_four_styles_and_american_english_before_the_others()
    {
        var face = FaceOf(
            (1, 0, 0, Family, "Mac Family"),
            (3, 1, 0x40C, Family, "Famille Demi"),
            (3, 1, 0x409, Family, "Test SemiBold"),
            (3, 1, 0x409, Style, "Regular"),
            (3, 1, 0x40C, TypographicFamily, "Famille"),
            (3, 1, 0x809, TypographicFamily, "British Test"),
            (0, 3, 0, TypographicFamily, "Unicode Test"),
            (3, 1, 0x409, TypographicFamily, "Test"),
            (3, 1, 0x409, TypographicStyle, "SemiBold"),
            (3, 1, 0x409, PostScript, "Test-SemiBold"));

        face.Family.Should().Be(PdfFontFamily.Create("Test"));
        face.FamilyNames.Select(family => family.Value).Should().Equal("Test", "British Test", "Unicode Test", "Famille", "Test SemiBold", "Mac Family", "Famille Demi");
        face.StyleNames.Should().Equal("SemiBold", "Regular");
        (face.StyleName, face.PostScriptName).Should().Be(("SemiBold", "Test-SemiBold"));
    }

    [Fact]
    public void A_name_met_again_is_given_once_and_one_that_is_no_family_left_out()
    {
        var face = FaceOf(
            (3, 1, 0x409, Family, "Test"), (1, 0, 0, Family, "TEST "), (3, 1, 0x40C, Family, "Te\nst"), (3, 1, 0x40C, Style, " "), (3, 1, 0x409, 4, "Test Full"), (3, 1, 0x409, 13, "A license"));

        face.FamilyNames.Should().Equal(PdfFontFamily.Create("Test"));
        face.StyleNames.Should().BeEmpty();
        (face.StyleName, face.PostScriptName).Should().Be((null, null));
    }

    [Fact]
    public void A_macintosh_name_is_read_in_its_roman_script_alone()
    {
        // 0x8E is é in Mac OS Roman, which Latin-1 writes U+008E; script 1 is Japanese.
        var face = FaceOf((1, 0, 0, Family, "Caf\u008E"), (1, 1, 11, Family, "\u0083\u0084"), (2, 0, 0, Family, "ISO"));

        face.FamilyNames.Should().Equal(PdfFontFamily.Create("Café"));
    }

    [Fact]
    public void Names_that_run_past_the_table_are_told_and_the_others_given()
    {
        var table = Name((3, 1, 0x409, Family, "Test"), (3, 1, 0x409, Style, "Regular"));

        var (program, diagnostics) = Open(Sound().With("name", table[..^1]).ToArray());
        var face = program.ReadFace();

        (face.Family, face.StyleName).Should().Be((PdfFontFamily.Create("Test"), null));
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.FontProgramTableTruncated);
    }

    [Fact]
    public void A_table_that_lists_more_names_than_it_holds_gives_those_it_holds()
    {
        var names = FontNames.Read([.. Words(0, 0xFFFF, 0), .. Words(3, 1, 0x409, PostScript, 2, 0)]);

        names.PostScriptName.Should().Be("\0");
        names.IsTruncated.Should().BeTrue();
        FontNames.Read([]).IsTruncated.Should().BeFalse();
    }

    [Fact]
    public void Names_that_share_their_text_are_decoded_once_and_those_that_do_not_up_to_a_bound()
    {
        const int Length = 60_000;
        var text = Encoding.BigEndianUnicode.GetBytes(new string('a', Length / 2));
        var records = (Func<int, int> at, int count) => Enumerable.Range(0, count).SelectMany(i => Words(3, 1, 0x40C, Family, Length - at(i), at(i))).ToArray();

        // Every record of the first table names the same bytes; each of the second, bytes of its own two further on.
        var shared = FontNames.Read([.. Words(0, 1000, 6 + 12_000), .. records(_ => 0, 1000), .. text]);
        var apart = FontNames.Read([.. Words(0, 1000, 6 + 12_000), .. records(i => 2 * i, 1000), .. text]);

        (shared.Families.Count, shared.IsTruncated).Should().Be((1, false));
        (apart.Families.Count, apart.IsTruncated).Should().Be((FontNames.MaxNameBytes / Length, true));
    }

    [Fact]
    public void A_text_that_names_a_font_in_many_ways_is_decoded_once()
    {
        const int Length = 64_000;
        (int Platform, int Language)[] places = [(0, 3), (3, 0x407), (3, 0x409)];
        List<int> kinds = [1, 2, 16];
        var records = places.SelectMany(place => kinds.SelectMany(name => Words(place.Platform, 1, place.Language, name, Length, 0)));
        var text = Encoding.BigEndianUnicode.GetBytes(new string('a', Length / 2) + "PS");

        var names = FontNames.Read([.. Words(0, 10, 6 + 120), .. records, .. Words(3, 1, 0x409, 6, 4, Length), .. text]);

        (names.Styles.Count, names.PostScriptName, names.IsTruncated).Should().Be((1, "PS", false));
    }

    [Fact]
    public void Names_after_one_past_the_bound_are_still_read()
    {
        const int Length = 60_000;
        var records = Enumerable.Range(0, 10).SelectMany(i => Words(3, 1, 0x40C, Family, Length - (2 * i), 2 * i));
        var text = Encoding.BigEndianUnicode.GetBytes(new string('a', Length / 2) + "PS");

        var names = FontNames.Read([.. Words(0, 11, 6 + 132), .. records, .. Words(3, 1, 0x409, 6, 4, Length), .. text]);

        (names.PostScriptName, names.IsTruncated).Should().Be(("PS", true));
    }

    private static PdfFontFace FaceOf(params (int, int, int, int, string)[] names)
    {
        var (program, diagnostics) = Open(Sound().With("name", Name(names)).ToArray());
        var face = program.ReadFace();
        diagnostics.Should().BeEmpty();
        return face;
    }

    [Fact]
    public void A_record_the_table_does_not_hold_is_told()
    {
        FontNames.Read(Words(0, 1, 6)).IsTruncated.Should().BeTrue();
    }

    [Fact]
    public void One_text_is_read_for_each_platform_as_that_platform_writes_it()
    {
        // Both records name the same four bytes.
        byte[] table = [.. Words(0, 2, 30), .. Words(3, 1, 0x409, 1, 4, 0), .. Words(1, 0, 0, 1, 4, 0), .. "ABCD"u8];

        FontNames.Read(table).Families.Select(family => family.Value).Should().Equal("\u4142\u4344", "ABCD");
    }

    [Theory]
    [InlineData(8, false)]
    [InlineData(10, true)]
    public void Names_are_decoded_to_the_bound_and_no_further(int last, bool truncated)
    {
        // Four stretches of 65,534 bytes, and one of the eight left.
        byte[] table = [.. Words(0, 5, 66), .. Enumerable.Range(0, 5).SelectMany(i => Words(3, 1, 0x409, 2, i < 4 ? 65_534 : last, 2 * i)), .. new byte[65_600]];

        FontNames.Read(table).IsTruncated.Should().Be(truncated);
    }
}
