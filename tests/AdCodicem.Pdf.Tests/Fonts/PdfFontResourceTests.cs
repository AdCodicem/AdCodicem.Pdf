using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts.Embedding;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using static AdCodicem.Pdf.Tests.Fonts.FontPrograms;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>M08's seventh slice: the objects that describe a face embedded in a document.</summary>
public class PdfFontResourceTests
{
    [Theory]
    [InlineData(TestFonts.NotoSans, "CIDFontType2", "FontFile2", 10)]
    [InlineData(TestFonts.Stix, "CIDFontType0", "FontFile3", 2)]
    public void A_font_is_described_as_its_outlines_ask(string file, string subtype, string program, int glyphs)
    {
        var (resource, source) = Resource(file);
        var glyph = source.GlyphOf('A');
        resource.TryUse(glyph, "A", out var code).Should().BeTrue();
        code.Should().Be(1);

        var font = Written(resource, listsGlyphs: false);

        Name(font, "Subtype").Should().Be("Type0");
        Name(font, "Encoding").Should().Be("Identity-H");
        Name(font, "BaseFont").Should().MatchRegex("^[A-Z]{6}\\+[!-~]+$");
        var descendant = font.Get(PdfName.Get("DescendantFonts")).Should().BeOfType<PdfArray>().Which[0].Resolve().Should().BeOfType<PdfDictionary>().Subject;
        Name(descendant, "Subtype").Should().Be(subtype);
        Name(descendant, "BaseFont").Should().Be(Name(font, "BaseFont"));
        descendant.ContainsKey(PdfName.Get("CIDToGIDMap")).Should().Be(subtype == "CIDFontType2");
        var descriptor = Dictionary(descendant, "FontDescriptor");
        Name(descriptor, "FontName").Should().Be(Name(font, "BaseFont"));
        descriptor.ContainsKey(PdfName.Get("CIDSet")).Should().BeFalse();
        var embedded = Open(Decoded(descriptor, program)).Program;
        embedded.GlyphCount.Should().Be(glyphs);
        embedded.AdvanceOf(1).Should().Be(source.AdvanceOf(glyph));
    }

    [Theory]
    [InlineData(1, new byte[] { 0xFF, 0b1100_0000 })]
    [InlineData(14, new byte[] { 0xFF, 0b1111_1110 })]
    [InlineData(15, new byte[] { 0xFF, 0xFF })]
    [InlineData(16, new byte[] { 0xFF, 0xFF, 0b1000_0000 })]
    public void The_glyphs_of_the_program_are_listed_where_the_document_asks(int used, byte[] expected)
    {
        var (resource, _) = Resource(TestFonts.NotoSans);

        for (var glyph = 36; glyph < 36 + used; glyph++)
        {
            resource.TryUse(glyph, "x", out _).Should().BeTrue();
        }

        var descendant = Written(resource, listsGlyphs: true).Get(PdfName.Get("DescendantFonts")).Should().BeOfType<PdfArray>().Which[0].Resolve().Should().BeOfType<PdfDictionary>().Subject;

        Decoded(Dictionary(descendant, "FontDescriptor"), "CIDSet").Should().Equal(expected);
    }

    [Theory]
    [InlineData("500 500 500", 500, "[]")]
    [InlineData("500 600 700 500", 500, "[1 [600 700]]")]
    [InlineData("500 600 500 700 500", 500, "[1 [600] 3 [700]]")]
    [InlineData("500 500 500 500 500 600 600 600 600", 500, "[5 8 600]")]
    [InlineData("500 500 500 500 500 600 600 600", 500, "[5 [600 600 600]]")]
    [InlineData("500 500 500 500 500 700 600 600 600 600 700", 500, "[5 [700] 6 9 600 10 [700]]")]
    [InlineData("700 600", 600, "[0 [700]]")]
    public void Widths_take_their_shortest_form(string widths, int usual, string expected)
    {
        int[] values = [.. widths.Split(' ').Select(int.Parse)];

        CidWidths.MostFrequent(values).Should().Be(usual);
        Text(CidWidths.Write(values, usual)).Should().Be(expected);
    }

    [Fact]
    public void A_code_maps_to_all_its_text_and_codes_that_follow_share_a_range()
    {
        var lines = Map(["", "ffi", "a", "b", "c", "", "e\u0301", "\U0001D400", "z", "\uD800"]);

        lines.Should().ContainInOrder(
            "5 beginbfchar", "<0001> <006600660069>", "<0006> <00650301>", "<0007> <D835DC00>", "<0008> <007A>", "<0009> <FFFD>", "endbfchar",
            "1 beginbfrange", "<0002> <0004> <0061>", "endbfrange");
        lines.Should().ContainInOrder("1 begincodespacerange", "<0000> <FFFF>", "endcodespacerange");
    }

    [Fact]
    public void A_code_maps_to_no_character_that_pdfa_and_pdfua_refuse()
    {
        var lines = Map(["", "\0", "\u0001", "\uFEFE", "\uFEFF", "\uFFFD", "\uFFFE", "\uFFFF", "a\0\uFEFF"]);

        lines.Should().Contain(["<0001> <FFFD>", "<0002> <0001>", "<0003> <FEFE>", "<0004> <2060>", "<0005> <FFFD>", "<0006> <FFFD>", "<0007> <FFFF>", "<0008> <0061FFFD2060>"]);
        lines.Should().NotContain(line => line.EndsWith("beginbfrange", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(119, 119)]
    [InlineData(120, 120)]
    [InlineData(20_000, 120)]
    public void The_name_of_a_font_is_cut_where_a_name_of_a_file_ends(int length, int written)
    {
        var font = FontFile.Sound().With("name", FontFile.Name((3, 1, 0x409, 6, "(/#\u0001é " + new string('~', length))));
        var program = Open(font.ToArray()).Program;
        var resource = new PdfFontResource(program.ReadFace(), program);
        resource.TryUse(1, "A", out _).Should().BeTrue();

        Name(Written(resource, listsGlyphs: false), "BaseFont")[7..].Should().Be(new string('~', written));
        resource.Name.Should().HaveLength(written);
    }

    [Fact]
    public void A_range_ends_where_the_last_byte_of_a_code_or_of_a_character_would_carry()
    {
        // Code 1 is U+00F0: U+0100 is code 17, and code 256 is U+01EF.
        var lines = Map(["", .. Enumerable.Range(0xF0, 300).Select(character => ((char)character).ToString())]);

        lines.Should().ContainInOrder(
            "4 beginbfrange", "<0001> <0010> <00F0>", "<0011> <00FF> <0100>", "<0100> <0110> <01EF>", "<0111> <012C> <0200>", "endbfrange");
    }

    [Fact]
    public void Texts_of_several_characters_and_halves_of_pairs_share_no_range() =>
        Map(["", "ab", "b", "cd", "d", "de", "\uD800", "\uD801"]).Should().ContainInOrder(
            "7 beginbfchar", "<0001> <00610062>", "<0002> <0062>", "<0003> <00630064>", "<0004> <0064>", "<0005> <00640065>", "<0006> <FFFD>", "<0007> <FFFD>", "endbfchar");

    [Theory]
    [InlineData(100, "100 beginbfchar")]
    [InlineData(101, "100 beginbfchar", "1 beginbfchar")]
    public void A_block_holds_a_hundred_entries_at_most(int count, params string[] blocks)
    {
        var lines = Map(["", .. Enumerable.Range(0, count).Select(index => $"{(char)('a' + (index % 26))}x")]);

        lines.Where(line => line.EndsWith("beginbfchar", StringComparison.Ordinal)).Should().Equal(blocks);
    }

    [Fact]
    public void A_text_longer_than_a_destination_holds_is_refused()
    {
        var (resource, _) = Resource(TestFonts.NotoSans);

        resource.TryUse(36, new string('A', 256), out _).Should().BeTrue();
        FluentActions.Invoking(() => resource.TryUse(36, new string('A', 257), out _)).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void The_same_text_drawn_twice_gives_the_same_bytes()
    {
        Bytes().Should().Equal(Bytes());

        static byte[] Bytes()
        {
            var (resource, source) = Resource(TestFonts.NotoSans);

            foreach (var letter in "Pièce n° 2 — « Été »")
            {
                resource.TryUse(source.GlyphOf(letter), letter.ToString(), out _).Should().BeTrue();
            }

            return File(resource, listsGlyphs: true);
        }
    }

    [Theory]
    [InlineData(TestFonts.NotoSansLatin, "FontFile2")]
    [InlineData(TestFonts.Stix, "FontFile3")]
    public void A_face_whose_license_forbids_a_subset_is_embedded_whole_under_its_own_name(string file, string key)
    {
        var program = Open(TestFonts.Read(file)).Program;
        var face = program.ReadFace();
        var kept = new Pdf.Fonts.PdfFontFace(face.Weight, face.Width, face.Permissions with { AllowsSubsetting = false }, face.Coverage)
        {
            PostScriptName = face.PostScriptName,
            GlyphCount = face.GlyphCount,
        };
        var resource = new PdfFontResource(kept, program);
        var glyph = program.GlyphOf('A');

        resource.TryUse(glyph, "A", out var code).Should().BeTrue();
        code.Should().Be((ushort)glyph);
        resource.TryUse(glyph, "A", out code).Should().BeTrue();
        code.Should().Be((ushort)glyph);
        resource.TryUse(glyph, "Α", out code).Should().BeTrue();
        code.Should().Be((ushort)program.GlyphCount, "a second text has a number after those of the face");

        var font = Written(resource, listsGlyphs: false);
        Name(font, "BaseFont").Should().Be(face.PostScriptName);
        Encoding.ASCII.GetString(Decoded(font, "ToUnicode")).Should().Contain($"<{glyph:X4}> <0041>").And.Contain($"<{program.GlyphCount:X4}> <0391>").And.Contain("2 beginbfchar");
        var descendant = font.Get(PdfName.Get("DescendantFonts")).Should().BeOfType<PdfArray>().Which[0].Resolve().Should().BeOfType<PdfDictionary>().Subject;
        var embedded = Open(Decoded(Dictionary(descendant, "FontDescriptor"), key)).Program;
        embedded.GlyphCount.Should().Be(program.GlyphCount + 1);
        Enumerable.Range(0, program.GlyphCount).Select(embedded.BoxOf).Should().Equal(Enumerable.Range(0, program.GlyphCount).Select(program.BoxOf));
        embedded.BoxOf(code).Should().Be(program.BoxOf(glyph));
    }

    [Fact]
    public void The_box_of_a_glyph_is_worked_out_once()
    {
        var (resource, program) = Resource(TestFonts.Stix);
        var glyph = program.GlyphOf('A');
        var box = resource.BoxOf(glyph);
        var cost = program.Cost;

        resource.BoxOf(glyph).Should().Be(box).And.NotBeNull();

        program.Cost.Should().Be(cost, "its charstring runs once");
    }

    private static (PdfFontResource Resource, Pdf.Fonts.PdfFontProgram Program) Resource(string file)
    {
        var program = Open(TestFonts.Read(file)).Program;
        return (new PdfFontResource(program.ReadFace(), program), program);
    }

    private static string[] Map(string[] texts) => Encoding.ASCII.GetString(UnicodeMap.Write(texts)).Split('\n');

    /// <summary>Writes a document whose catalog names the font, and nothing else.</summary>
    private static byte[] File(PdfFontResource resource, bool listsGlyphs)
    {
        using var output = new MemoryStream();
        using var writer = new PdfWriter(output, "1.7");
        var (font, catalog) = (writer.Reserve(), writer.Reserve());
        resource.Write(writer, font, compressed: false, grouped: false, listsGlyphs);
        var root = new PdfDictionary(2);
        root.Set(PdfName.Type, PdfName.Catalog);
        root.Set(PdfName.Font, PdfObjectCopier.Own(font));
        writer.WriteObject(catalog, root, BalancedPageTree.OwnNumbers.Instance);
        var trailer = new PdfDictionary(1);
        trailer.Set(PdfName.Root, PdfObjectCopier.Own(catalog));
        writer.Finish(trailer);
        return output.ToArray();
    }

    private static PdfDictionary Written(PdfFontResource resource, bool listsGlyphs) =>
        Dictionary(new PdfReader().Open(File(resource, listsGlyphs)).Catalog!, "Font");

    private static PdfDictionary Dictionary(PdfDictionary parent, string key) => parent.Get(PdfName.Get(key)).Should().BeOfType<PdfDictionary>().Subject;

    private static string Name(PdfDictionary dictionary, string key) => dictionary.Get(PdfName.Get(key)).Should().BeOfType<PdfName>().Which.Value;

    private static byte[] Decoded(PdfDictionary dictionary, string key) => dictionary.Get(PdfName.Get(key)).Should().BeOfType<PdfStream>().Which.Decode().ToArray();

    private static string Text(PdfArray array) => $"[{string.Join(' ', array.Select(item => item is PdfArray inner ? Text(inner) : ((PdfInteger)item).Value.ToString(System.Globalization.CultureInfo.InvariantCulture)))}]";
}
