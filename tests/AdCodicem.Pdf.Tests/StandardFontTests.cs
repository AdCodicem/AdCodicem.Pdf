using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Fonts.Standard;
using AdCodicem.Pdf.StandardFonts;

namespace AdCodicem.Pdf.Tests;

/// <summary>M08's fourth slice: the standard 14 fonts' metrics and encodings, and the Adobe Glyph List, as Adobe and ISO 32000 give them.</summary>
public class StandardFontTests
{
    public static TheoryData<string> Names => [.. StandardFontMetrics.All.ToArray().Select(font => font.Name)];

    [Fact]
    public void Generating_the_tables_gives_the_committed_ones()
    {
        var generated = Generator.Generate(Generator.FindRepository(AppContext.BaseDirectory));

        generated.Should().HaveCount(2);

        foreach (var (path, text) in generated)
        {
            (File.ReadAllText(path).ReplaceLineEndings("\n") == text).Should().BeTrue(
                $"{Path.GetFileName(path)} is what `dotnet run --project tools/AdCodicem.Pdf.StandardFonts -- generate` writes");
        }
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void A_font_has_the_widths_and_the_codes_of_its_metrics_file(string name)
    {
        var font = StandardFontMetrics.Find(name)!;
        var own = font.Glyphs == StandardGlyphs.Latin ? SimpleEncoding.Standard : font.Encoding;
        var file = Path.Combine(Generator.FindRepository(AppContext.BaseDirectory), "tools/AdCodicem.Pdf.StandardFonts/source", name + ".afm");
        var glyphs = 0;
        var codes = new HashSet<int>();

        foreach (var line in File.ReadLines(file).Where(line => line.StartsWith("C ", StringComparison.Ordinal)))
        {
            // C 65 ; WX 722 ; N A ; B 14 0 654 718 ;
            var fields = line.Split(';', StringSplitOptions.TrimEntries);
            var (code, width, glyph) = (int.Parse(fields[0][2..], CultureInfo.InvariantCulture), int.Parse(fields[1][3..], CultureInfo.InvariantCulture), fields[2][2..]);
            var index = font.Glyphs.Names.IndexOf(glyph);

            index.Should().BeGreaterThanOrEqualTo(0, glyph);
            font.Glyphs.NameOf(index).Should().Be(glyph);
            font.WidthOf(index).Should().Be(width, glyph);
            glyphs++;

            if (code >= 0)
            {
                codes.Add(code);
                own.GlyphOf((byte)code).Should().Be(index, glyph);
                font.WidthOf((byte)code, own).Should().Be(width);
            }
        }

        glyphs.Should().Be(font.Glyphs.Names.Count);
        Enumerable.Range(0, 256).Where(code => !codes.Contains(code)).Should().OnlyContain(code => own.GlyphOf((byte)code) == -1 && font.WidthOf((byte)code, own) == 0);
    }

    [Fact]
    public void A_name_that_is_none_of_the_fourteen_is_no_font()
    {
        StandardFontMetrics.All.Length.Should().Be(14);
        StandardFontMetrics.Find("Arial").Should().BeNull();
        StandardFontMetrics.Find("helvetica").Should().BeNull();
    }

    [Fact]
    public void WinAnsi_is_the_code_page_it_is_named_for()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var page = Encoding.GetEncoding(1252, EncoderFallback.ExceptionFallback, DecoderFallback.ReplacementFallback);
        int[] unused = [0x7F, 0x81, 0x8D, 0x8F, 0x90, 0x9D];

        for (var code = 32; code < 256; code++)
        {
            if (unused.Contains(code))
            {
                SimpleEncoding.WinAnsi.Glyphs.NameOf(SimpleEncoding.WinAnsi.GlyphOf((byte)code)).Should().Be("bullet", "a code left unused shows a bullet (ISO 32000-1, D.2, note 3)");
                continue;
            }

            var character = page.GetChars([(byte)code])[0];
            SimpleEncoding.WinAnsi.TryEncode(character, out var written).Should().BeTrue($"U+{(int)character:X4} has a code");
            written.Should().Be((byte)code);
        }

        SimpleEncoding.WinAnsi.GlyphOf(31).Should().Be(-1);
        SimpleEncoding.WinAnsi.TryEncode('\u0104', out _).Should().BeFalse("the font has the glyph, and the encoding no code for it");
        SimpleEncoding.WinAnsi.Name.Should().Be("WinAnsiEncoding");
    }

    [Theory]
    [InlineData('A', 65)]
    [InlineData('\u00C4', 128)]
    [InlineData('\u00E9', 142)]
    [InlineData('\u2022', 165)]
    [InlineData('\u0152', 206)]
    [InlineData('\u00A0', 202)]
    [InlineData('\uFB01', 222)]
    [InlineData('\u02C7', 255)]
    public void MacRoman_has_the_codes_the_standard_gives(char character, byte code)
    {
        SimpleEncoding.MacRoman.TryEncode(character, out var written).Should().BeTrue();
        written.Should().Be(code);
    }

    [Theory]
    [InlineData('\u03B1', 97)]
    [InlineData('\u03A9', 87)]
    [InlineData('\u2126', 87)]
    [InlineData('\u0394', 68)]
    [InlineData('\u03BC', 109)]
    [InlineData('\u20AC', 160)]
    [InlineData('\u222B', 242)]
    public void Symbol_shows_the_greek_letters_and_the_signs_that_look_like_them(char character, byte code)
    {
        SimpleEncoding.Symbol.TryEncode(character, out var written).Should().BeTrue();
        written.Should().Be(code);
        SimpleEncoding.WinAnsi.TryEncode('\u03B1', out _).Should().BeFalse();
    }

    [Fact]
    public void ZapfDingbats_shows_the_dingbats_unicode_took_from_it()
    {
        SimpleEncoding.Dingbats.TryEncode('\u2714', out var check).Should().BeTrue();
        check.Should().Be((byte)'4');
        SimpleEncoding.Dingbats.TryEncode('\u2701', out var scissors).Should().BeTrue();
        scissors.Should().Be((byte)'!');
    }

    [Theory]
    [InlineData("Helvetica", 718, -207, 718, 523, 0, 88)]
    [InlineData("Times-Italic", 683, -217, 653, 441, -15.5, 76)]
    [InlineData("Courier-Bold", 629, -157, 562, 439, 0, 106)]
    [InlineData("Symbol", 1010, -293, 0, 0, 0, 85)]
    [InlineData("ZapfDingbats", 820, -143, 0, 0, 0, 90)]
    public void A_font_has_the_shape_its_metrics_file_gives(string name, int ascender, int descender, int capHeight, int xHeight, double angle, int stem)
    {
        var shape = StandardFontMetrics.Find(name)!.Shape;

        (shape.Ascender, shape.Descender, shape.CapHeight, shape.XHeight, shape.ItalicAngle, shape.Stem).Should().Be((ascender, descender, capHeight, xHeight, angle, stem));
        (shape.Box.Left < shape.Box.Right && shape.Box.Bottom < shape.Box.Top && shape.UnderlinePosition < 0 && shape.UnderlineThickness > 0).Should().BeTrue();
    }

    [Theory]
    [InlineData("A", "A")]
    [InlineData("Eacute", "\u00C9")]
    [InlineData("fi", "\uFB01")]
    [InlineData("zukatakana", "\u30BA")]
    [InlineData("dalethatafpatah", "\u05D3\u05B2")]
    [InlineData("nosuchglyph", null)]
    [InlineData("", null)]
    [InlineData("\u00C9", null)]
    public void The_glyph_list_gives_the_characters_a_name_stands_for(string name, string? characters)
    {
        AdobeGlyphList.Find(name).Should().Be(characters);
    }

    [Fact]
    public void The_glyph_list_is_adobes_whole()
    {
        var file = Path.Combine(Generator.FindRepository(AppContext.BaseDirectory), "tools/AdCodicem.Pdf.StandardFonts/source/glyphlist.txt");
        var count = 0;

        foreach (var line in File.ReadLines(file).Where(line => line.Length > 0 && line[0] != '#'))
        {
            var (name, values) = (line[..line.IndexOf(';')], line[(line.IndexOf(';') + 1)..]);
            AdobeGlyphList.Find(name).Should().Be(string.Concat(values.Split(' ').Select(value => (char)Convert.ToInt32(value, 16))), name);
            count++;
        }

        count.Should().Be(4281).And.Be(AdobeGlyphList.Count);
    }
}
