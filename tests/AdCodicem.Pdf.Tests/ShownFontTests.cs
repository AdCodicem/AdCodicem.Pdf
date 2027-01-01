using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>M11's eleventh slice: how far a font of a file moves the text it shows, by its dictionaries alone (ISO 32000-1, 9.6 to 9.7).</summary>
public class ShownFontTests
{
    [Theory]
    [InlineData("/Subtype /Type1 /FirstChar 65 /Widths [500 600]", "AB", 1100)]
    [InlineData("/Subtype /Type1 /FirstChar 65 /Widths [500 600]", "@AC", 500, "a code outside the widths has none, where no descriptor gives one")]
    [InlineData("/Subtype /TrueType /FirstChar 65 /Widths [500 /X] /FontDescriptor << /MissingWidth 250 >>", "ABC", 1000, "nor has one whose width is no number")]
    [InlineData("/Subtype /TrueType /Widths [500]", "\0A", 500, "the first code is 0 where none is given")]
    [InlineData("/Subtype /TrueType /FirstChar -9223372036854775807 /Widths [500]", "A", 0)]
    [InlineData("/Subtype /TrueType /FirstChar 9223372036854775807 /Widths [500]", "A", 0)]
    [InlineData("/Subtype /Type3 /FontMatrix [0.002 0 0 1 0 0] /FirstChar 65 /Widths [500]", "A", 1000)]
    [InlineData("/Subtype /Type3 /FontMatrix [] /FirstChar 65 /Widths [500]", "A", 500)]
    [InlineData("/Subtype /TrueType /FontMatrix [1 0 0 1 0 0] /FirstChar 65 /Widths [500]", "A", 500, "only a Type 3 font has a matrix")]
    [InlineData("/Subtype /Type1 /BaseFont /Helvetica", "A i", 1167, "a reader has the standard fonts' widths")]
    [InlineData("/Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding", "\u0092", 222)]
    [InlineData("/Subtype /Type1 /BaseFont /Helvetica /Encoding /MacRomanEncoding", "\u0080", 667)]
    [InlineData("/Subtype /Type1 /BaseFont /Symbol /Encoding /WinAnsiEncoding", "a", 631, "a font of symbols has its own")]
    [InlineData("/Subtype /Type1 /BaseFont /Helvetica /Encoding << /BaseEncoding /WinAnsiEncoding /Differences [65 /i /W null 97 /nosuch 300 /W -5 /W] >>", "AB\u0092", 1388)]
    [InlineData("/Subtype /Type0 /Encoding /Identity-H /DescendantFonts [<< /W [65 [500 600] 70 72 100 80 /X 90 1] >>]", "\0A\0B\0G\0Z", 2200, "past what is no range, the array is read on")]
    [InlineData("/Subtype /Type0 /Encoding /Identity-H /DescendantFonts [<< /DW 300 /W [70 72 100 65 [500]] >>]", "\0A\0F\0B", 900, "in whatever order")]
    [InlineData("/Subtype /Type0 /Encoding /Identity-H /DescendantFonts [<< /DW 300 /W [65 66 1 65 65 2 65] >>]", "\0A", 2)]
    [InlineData("/Subtype /Type0 /Encoding /Identity-H", "\0A", 1000)]
    [InlineData("/Subtype /Type0 /Encoding /Identity-V", "\0A", -1000)]
    [InlineData("/Subtype /Type0 /Encoding /Identity-V /DescendantFonts [<< /DW2 [880 -700] /W2 [65 [-500 1 2 -400 3 4] 70 72 -100 5 6] >>]", "\0A\0B\0F\0C", -1700)]
    [InlineData("/Subtype /Type0 /Encoding /Identity-V /DescendantFonts [<< /DW2 [880 -700] /W2 [65 [-500 1 2 -400]] >>]", "\0A\0B", -1200, "a character has three numbers or none")]
    public void A_font_s_dictionaries_say_how_far_its_text_goes(string font, string codes, double thousandths, string because = "")
    {
        var advance = Measure(font, codes);
        (advance.Glyphs * 1000).Should().BeApproximately(thousandths, 1e-9, because);
        advance.IsKnown.Should().BeTrue();
    }

    [Theory]
    [InlineData("/Subtype /TrueType /BaseFont /Verdana", "A", 0)]
    [InlineData("/Subtype /Type1", "A", 0)]
    [InlineData("/Subtype /Type1 /BaseFont /Helvetica", "\u0092A", 667)]
    [InlineData("/Subtype /Type1 /BaseFont /Helvetica /Encoding << /Differences [97 /nosuch] >>", "aA", 667)]
    [InlineData("/Subtype /Type0 /Encoding /90ms-RKSJ-H /DescendantFonts [<< /DW 800 >>]", "ABC", 1200)]
    [InlineData("/Subtype /Type0", "AB", 1000)]
    public void A_font_that_does_not_say_is_guessed(string font, string codes, double thousandths)
    {
        var advance = Measure(font, codes);
        (advance.Glyphs * 1000).Should().BeApproximately(thousandths, 1e-9);
        advance.IsKnown.Should().BeFalse();
        Measure(font, "").IsKnown.Should().BeTrue("nothing is nowhere");
    }

    [Theory]
    [InlineData("1 begincodespacerange <00> <7F> endcodespacerange 1 begincidrange <41> <42> 5 endcidrange 1 begincidchar <43> 9 endcidchar", "ABC", 3, 500 + 50 + 100)]
    [InlineData("2 begincodespacerange <00> <7F> <8140> <9FFC> endcodespacerange 1 begincidrange <8140> <8142> 5 <20> <20> 6 endcidrange", " \u0081\u0042 ", 3, 50 + 62.5 + 50)]
    [InlineData("1 begincodespacerange <0000> <FFFF> endcodespacerange 1 begincidrange <0000> <FFFF> 0 endcidrange", "\0\u0005\0", 2, 500 + 200)]
    [InlineData("1 begincodespacerange <00000000> <0010FFFF> endcodespacerange 1 begincidchar <00010041> 5 endcidchar", "\0\u0001\0A", 1, 500)]
    [InlineData("1 begincodespacerange <000000> <00FFFF> endcodespacerange 1 begincidchar <000041> 5 endcidchar", "\0\0A", 1, 500)]
    [InlineData("2 begincodespacerange <8000> <8FFF> <80> <80> endcodespacerange 1 begincidchar <80> 5 endcidchar", "\u0080A", 2, 500 + 200, false, "the shortest code space that has a code wins, and what none has is as short as the shortest")]
    [InlineData("1 begincodespacerange <80FF> <8F00> endcodespacerange 1 begincidchar <8042> 5 endcidchar", "\u0080B", 1, 500, true, "a code space whose range is empty has nothing")]
    [InlineData("2 begincodespacerange <0000> <FFFF> <9000> <20FF> endcodespacerange", "\u0030A", 1, 200, true, "nor does it take from another: its first bytes run backwards")]
    [InlineData("2 begincodespacerange <0000> <FFFF> <00F0> <FF20> endcodespacerange", "\u0010\u0080", 1, 200, true, "or its second ones")]
    [InlineData("begincodespacerange <0000000000> <11> endcodespacerange begincidrange <00> <01> /X", "A", 1, 200, false)]
    [InlineData("", "AB", 2, 400, false)]
    public void A_cmap_of_the_file_says_what_its_codes_are(string program, string codes, int characters, double thousandths, bool isKnown = true, string because = "")
    {
        var advance = Composite(program, "").Measure(Encoding.Latin1.GetBytes(codes));
        advance.Characters.Should().Be(characters, because);
        (advance.Glyphs * 1000).Should().BeApproximately(thousandths, 1e-9, because);
        advance.IsKnown.Should().Be(isKnown, because);
    }

    [Fact]
    public void The_byte_32_alone_is_a_space()
    {
        const string both = "2 begincodespacerange <00> <7F> <8120> <8120> endcodespacerange 1 begincidrange <00> <7F> 0 <8120> <8120> 7 endcidrange";
        Composite(both, "").Measure(Encoding.Latin1.GetBytes(" \u0081  a")).Spaces.Should().Be(2);
        Measure("/Subtype /Type1 /Widths []", "a b ").Spaces.Should().Be(2);
        Measure("/Subtype /Type0 /Encoding /Identity-H", "  ").Spaces.Should().Be(0);
    }

    [Theory]
    [InlineData("", "", false)]
    [InlineData("/WMode 1 def", "", true)]
    [InlineData("/WMode 0 def", "/WMode 1", false)]
    [InlineData("/WMode /X 1 def /Y 1 def", "", false)]
    [InlineData("", "/WMode 1", true)]
    public void A_cmap_says_whether_it_writes_down(string program, string entries, bool isVertical) => Composite(program, entries).IsVertical.Should().Be(isVertical);

    [Theory]
    [InlineData("/Identity-H usecmap", "")]
    [InlineData("", "/UseCMap /Identity-H")]
    public void A_code_another_cmap_may_give_is_guessed(string program, string entries)
    {
        var font = Composite(program + " 1 begincodespacerange <00> <7F> endcodespacerange 1 begincidchar <41> 5 endcidchar", entries);
        font.Measure("A"u8).IsKnown.Should().BeTrue();
        font.Measure("B"u8).IsKnown.Should().BeFalse();
    }

    [Fact]
    public void A_page_s_resources_give_a_font_by_its_name_or_by_a_graphics_state()
    {
        var fonts = new PdfResourceFonts(Parse(
            "/Font << /F1 << /Subtype /Type1 /Widths [500] >> /Bad 3 >> "
            + "/ExtGState << /G1 << /Font [<< /Subtype /Type1 /Widths [250] >> 12] >> /G2 << /Font [null 7] >> /G3 << /Font [1] >> /G4 << /LW 2 >> >>"), new ShownFonts(static _ => { }));

        fonts.Font(PdfName.Get("F1"))!.Measure("\0"u8).Glyphs.Should().Be(0.5);
        fonts.Font(PdfName.Get("F1")).Should().BeSameAs(fonts.Font(PdfName.Get("F1")));
        fonts.Font(PdfName.Get("Bad")).Should().BeNull();
        var (font, size) = fonts.StateFont(PdfName.Get("G1"))!.Value;
        (font!.Measure("\0"u8).Glyphs, size).Should().Be((0.25, 12));
        fonts.StateFont(PdfName.Get("G2")).Should().Be(((ShownFont?)null, 7d));
        fonts.StateFont(PdfName.Get("G3")).Should().BeNull();
        fonts.StateFont(PdfName.Get("G4")).Should().BeNull();
        fonts.StateFont(PdfName.Get("None")).Should().BeNull();
        new PdfResourceFonts(null, new ShownFonts(static _ => { })).Font(PdfName.Get("F1")).Should().BeNull();
    }

    [Fact]
    public void Fonts_are_kept_up_to_what_they_weigh_together()
    {
        var widths = $"0 [{string.Concat(Enumerable.Repeat("500 ", 50_000))}]";
        var weighed = new List<long>();
        var fonts = new ShownFonts(weighed.Add);
        var given = Enumerable.Range(0, 60).Select(_ => (PdfObject)Parse($"/Subtype /Type0 /Encoding /Identity-H /DescendantFonts [<< /W [{widths}] >>]")).ToList();

        given.ForEach(font => fonts.Of(font));
        weighed.Should().HaveCount(60).And.OnlyContain(static weight => weight > 1L << 20);

        fonts.Of(given[^1]);
        weighed.Should().HaveCount(60, "it was read last");

        given.ForEach(font => fonts.Of(font));
        weighed.Count.Should().BeInRange(61, 120, "the first were let go");
        var most = weighed.Count;
        fonts.Of(given[0]);
        fonts.Of(given[1]);
        fonts.Of(given[0]);
        weighed.Count.Should().BeInRange(most, most + 2, "those read since the others were let go are kept");
        given.Count(font => ReferenceEquals(fonts.Of(font), fonts.Of(font))).Should().Be(60);
    }

    [Fact]
    public void Fonts_that_weigh_all_that_is_kept_are_kept()
    {
        const int Widths = 121_553;
        var weighed = new List<long>();
        var fonts = new ShownFonts(weighed.Add);
        var given = Enumerable.Range(0, 23).Select(font =>
        {
            var descendant = new PdfDictionary();
            descendant.Set(PdfName.W, new PdfArray([PdfInteger.Create(0), new PdfArray(Enumerable.Repeat((PdfObject)PdfInteger.Create(500), font == 0 ? Widths - 7 : Widths))]));
            var composite = Parse("/Subtype /Type0 /Encoding /Identity-H").Clone();
            composite.Set(PdfName.Get("DescendantFonts"), new PdfArray([descendant]));
            return (PdfObject)composite;
        }).ToList();

        given.ForEach(font => fonts.Of(font));
        weighed.Sum().Should().Be(1L << 26);

        given.ForEach(font => fonts.Of(font));
        weighed.Should().HaveCount(23);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_cmap_is_read_as_far_as_a_font_may_be(bool isWhole)
    {
        const string program = "1 begincodespacerange <00> <7F> endcodespacerange 1 begincidchar <41> 5 endcidchar 1 begincidchar <42> 5 endcidchar";
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Font << /Subtype /Type0 /Encoding 3 0 R >> >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .Stream(3, "/Type /CMap", program)
            .BuildClassic(1);
        var limits = PdfReaderLimits.Default with { MaxFontLength = isWhole ? program.Length : program.IndexOf("<42>", StringComparison.Ordinal) };
        using var document = new PdfReader(PdfReaderOptions.Default with { Limits = limits }).Open(file);
        var font = ShownFont.Of(document.Catalog.GetDictionary(PdfName.Font)!);

        font.Measure("A"u8).IsKnown.Should().BeTrue();
        font.Measure("B"u8).IsKnown.Should().Be(isWhole, "what the rest gives is not known");
        document.Diagnostics.Where(static told => told.Code == PdfDiagnosticCode.LimitFontLength && told.Message.Contains(nameof(PdfReaderLimits.MaxFontLength)))
            .Should().HaveCount(isWhole ? 0 : 1);
        document.Diagnostics.Should().HaveCount(isWhole ? 0 : 1);
    }

    [Fact]
    public void A_cmap_weighs_the_table_its_code_spaces_make() =>
        Composite("2 begincodespacerange <00> <7F> <8140> <9FFC> endcodespacerange", "").Weight.Should().BeGreaterThan(256 * 256 * 4);

    [Fact]
    public void A_million_code_spaces_cost_what_reading_them_does()
    {
        var program = "1 begincodespacerange " + string.Concat(Enumerable.Repeat("<0000><FFFF>", 1_000_000));
        var started = ThreadCpuTime.Used;
        Composite(program, "").Measure("\0A"u8).Characters.Should().Be(1);
        (ThreadCpuTime.Used - started).Should().BeLessThan(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void Widths_an_array_gives_again_and_again_are_read_no_further_than_a_font_has_characters()
    {
        var shared = new PdfArray(Enumerable.Repeat((PdfObject)PdfInteger.Create(500), 1000));
        var descendant = new PdfDictionary();
        descendant.Set(PdfName.W, new PdfArray(Enumerable.Repeat(new PdfObject[] { PdfInteger.Create(0), shared }, 1000).SelectMany(static pair => pair)));
        var font = Parse("/Subtype /Type0 /Encoding /Identity-H").Clone();
        font.Set(PdfName.Get("DescendantFonts"), new PdfArray([descendant]));

        var read = ShownFont.Of(font);

        read.Measure("\0\u0001"u8).Should().Match<TextAdvance>(static advance => advance.Glyphs == 0.5 && !advance.IsKnown);
        read.Weight.Should().BeLessThan(4_000_000);
    }

    [Fact]
    public void Ranges_of_widths_are_read_no_further_than_a_font_has_characters()
    {
        var descendant = new PdfDictionary();
        descendant.Set(PdfName.W, new PdfArray(Enumerable.Repeat((PdfObject)PdfInteger.Create(5), 3 * 200_000)));
        var font = Parse("/Subtype /Type0 /Encoding /Identity-H").Clone();
        font.Set(PdfName.Get("DescendantFonts"), new PdfArray([descendant]));

        ShownFont.Of(font).Weight.Should().BeLessThan(4_000_000);
    }

    private static TextAdvance Measure(string font, string codes) => ShownFont.Of(Parse(font)).Measure(Encoding.Latin1.GetBytes(codes));

    private static ShownFont Composite(string program, string entries)
    {
        var font = Parse("/Subtype /Type0 /DescendantFonts [<< /DW 200 /W [5 5 500 6 6 50 7 7 62.5 9 9 100] >>]").Clone();
        font.Set(PdfName.Get("Encoding"), new PdfStream(Parse(entries), PdfStreamData.FromMemory(Encoding.Latin1.GetBytes(program))));
        return ShownFont.Of(font);
    }

    private static PdfDictionary Parse(string entries) => (PdfDictionary)new PdfObjectParser(Encoding.Latin1.GetBytes($"<< {entries} >>")).ParseObject();
}
