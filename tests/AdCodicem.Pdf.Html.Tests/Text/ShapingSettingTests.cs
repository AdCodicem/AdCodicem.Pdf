using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Fonts.Embedding;
using AdCodicem.Pdf.Html.Text;
using AdCodicem.Pdf.Tests.Fonts;
using AdCodicem.Pdf.Unicode;

namespace AdCodicem.Pdf.Html.Tests.Text;

/// <summary>The features, the languages and the ways of shaping a font is asked for.</summary>
public sealed class ShapingSettingTests
{
    [Theory]
    [InlineData("", "")]
    [InlineData("fr", "fr")]
    [InlineData("FR-ca", "fr")]
    [InlineData("gsw", "gsw")]
    [InlineData("zh", "zh")]
    [InlineData("zh-CN", "zh")]
    [InlineData("zh-HK", "zh-hk")]
    [InlineData("zh-Hant-MO", "zh-hk")]
    [InlineData("zh-Hant", "zh-hant")]
    [InlineData("zh-tw", "zh-hant")]
    [InlineData("zh-Hans-SG", "zh-hans")]
    [InlineData("x-private", "")]
    [InlineData("f", "")]
    [InlineData("english", "")]
    [InlineData("f1", "")]
    [InlineData("\u00E9\u00E9", "")]
    public void A_language_is_one_of_few(string written, string asked) => ShapingLanguage.Of(written).Should().Be(asked);

    [Fact]
    public void A_language_changes_the_letters_a_font_has_for_it()
    {
        // Noto Sans has the forms of Romanian for the letters Unicode calls s and t with a cedilla.
        var (romanian, french) = (ShapingBench.Shape("\u015F", "font-family: 'Noto Sans'", "ro-RO"), ShapingBench.Shape("\u015F", "font-family: 'Noto Sans'", "fr"));

        ShapingBench.Ids(romanian[0]).Should().NotEqual(ShapingBench.Ids(french[0]));
    }

    [Fact]
    public void Features_are_compared_by_what_they_set_the_last_of_a_tag_counting()
    {
        var (kern, liga) = (FontFeature.TagOf("kern"), FontFeature.TagOf("liga"));
        var features = FontFeatures.Of([new(liga, 0), new(kern, 0), new(liga, 1)]);

        features.Should().Be(FontFeatures.Of([new(kern, 0), new(liga, 1)])).And.NotBe(FontFeatures.Of([new(kern, 0), new(liga, 0)])).And.NotBe(FontFeatures.None);
        FontFeatures.None.Equals((object?)null).Should().BeFalse();
        features.ForShaper.Select(feature => ((uint)feature.Tag, feature.Value)).Should().Equal((kern, 0u), (liga, 1u));
        FontFeatures.Of([]).Should().BeSameAs(FontFeatures.None);
    }

    /// <summary>The unconditional ones of SpecialCasing.txt that letters of old texts have.</summary>
    [Theory]
    [InlineData("\u00DF", "", "SS", 0, 0)]
    [InlineData("\uFB00", "", "FF", 0, 0)]
    [InlineData("\uFB01", "tr", "FI", 0, 0)]
    [InlineData("\uFB02", "", "FL", 0, 0)]
    [InlineData("\uFB03", "", "FFI", 0, 0, 0)]
    [InlineData("a\uFB04i", "", "AFFLI", 0, 1, 1, 1, 2)]
    [InlineData("\uFB05\uFB06", "", "STST", 0, 0, 1, 1)]
    [InlineData("\u0149", "", "\u02BCN", 0, 0)]
    [InlineData("\u01F0", "", "J\u030C", 0, 0)]
    [InlineData("\u0390\u0587\u1FC7", "", "\u0399\u0308\u0301\u0535\u0552\u0397\u0342\u0399", 0, 0, 0, 1, 1, 2, 2, 2)]
    [InlineData("\u1F88", "", "\u1F88", 0)]
    [InlineData("i\u0131", "az", "\u0130I", 0, 1)]
    [InlineData("i\u0131A1", "", "IIA1", 0, 1, 2, 3)]
    public void A_letter_has_its_capitals_each_at_its_place(string text, string language, string capitals, params int[] places)
    {
        var (written, at) = (new char[Capitals.Longest * text.Length], new int[Capitals.Longest * text.Length]);

        var count = Capitals.Write(text, language, written, at);

        new string(written, 0, count).Should().Be(capitals);
        at.Take(count).Should().Equal(places);
        text.Count(Capitals.Has).Should().Be(text.Count(char.IsLower));
    }

    /// <summary>What the runtime says a letter's only capital is, and Unicode where it has several, those of Greek and of Armenian among them.</summary>
    [Fact]
    public void A_lowercase_letter_has_the_capitals_Unicode_gives_it()
    {
        var several = CapitalData.Letters.ToArray();
        several.Should().HaveCount(102).And.BeInAscendingOrder();
        CapitalData.Capitals.Length.Should().Be(Capitals.Longest * several.Length);

        for (var letter = '\0'; letter < char.MaxValue; letter++)
        {
            var isSeveral = several.Contains(letter) && char.IsLower(letter);
            var hasOne = char.IsLower(letter) && (letter == '\u0131' || char.ToUpperInvariant(letter) != letter);
            Capitals.Has(letter).Should().Be(isSeveral || hasOne, $"{(int)letter:X4} is asked for");

            var written = new char[Capitals.Longest];
            Capitals.Write([letter], "", written, new int[Capitals.Longest]).Should().BeInRange(isSeveral ? 2 : 1, isSeveral ? 3 : 1);
        }
    }

    [Fact]
    public void Small_capitals_are_imitated_for_a_letter_of_several_if_the_font_has_them_all()
    {
        // Without small capitals of Greek, and without Armenian.
        var runs = ShapingBench.Shape("\u039C\u03B1\u0390\u03BF\u03C5", "font-family: 'Noto Sans'; font-size: 20px; font-variant-caps: small-caps", "el");

        runs.Should().HaveCount(2);
        runs[1].Shaped.Run.Text.Should().Be("\u03B1\u0390\u03BF\u03C5");
        runs[1].Imitations.Should().Be(AdCodicem.Pdf.Content.GlyphImitations.SmallCapitals);
        Capitals.Has('\u0390', "el", runs[1].Shaped.Run.Face).Should().BeTrue();
        Capitals.Has('\u0587', "hy", runs[1].Shaped.Run.Face).Should().BeFalse();
    }

    /// <summary>Off is 0. What a tag sets comes last, over what a property says.</summary>
    [Theory]
    [InlineData("font-variant-ligatures: normal", "")]
    [InlineData("font-variant-ligatures: none", "calt=0 clig=0 dlig=0 hlig=0 liga=0")]
    [InlineData("font-variant-ligatures: common-ligatures", "clig=1 liga=1")]
    [InlineData("font-variant-ligatures: no-common-ligatures discretionary-ligatures", "clig=0 dlig=1 liga=0")]
    [InlineData("font-variant-ligatures: no-discretionary-ligatures historical-ligatures contextual", "calt=1 dlig=0 hlig=1")]
    [InlineData("font-variant-ligatures: no-historical-ligatures no-contextual", "calt=0 hlig=0")]
    [InlineData("letter-spacing: 1px; font-variant-ligatures: discretionary-ligatures", "clig=0 dlig=0 hlig=0 liga=0")]
    [InlineData("letter-spacing: 1px; font-feature-settings: 'liga'", "clig=0 dlig=0 hlig=0 liga=1")]
    [InlineData("font-variant-numeric: lining-nums proportional-nums diagonal-fractions ordinal slashed-zero", "frac=1 lnum=1 ordn=1 pnum=1 zero=1")]
    [InlineData("font-variant-numeric: oldstyle-nums tabular-nums stacked-fractions", "afrc=1 onum=1 tnum=1")]
    [InlineData("font-variant-east-asian: jis78 full-width ruby", "fwid=1 jp78=1 ruby=1")]
    [InlineData("font-variant-east-asian: jis83 proportional-width", "jp83=1 pwid=1")]
    [InlineData("font-variant-east-asian: jis90", "jp90=1")]
    [InlineData("font-variant-east-asian: jis04", "jp04=1")]
    [InlineData("font-variant-east-asian: simplified", "smpl=1")]
    [InlineData("font-variant-east-asian: traditional", "trad=1")]
    [InlineData("font-variant-caps: titling-caps; font-kerning: none", "kern=0 titl=1")]
    [InlineData("font-feature-settings: 'ss01'", "ss01=1")]
    [InlineData("font-feature-settings: 'ss01' on, 'kern' off, 'salt' 3", "kern=0 salt=3 ss01=1")]
    [InlineData("font-feature-settings: normal; font-kerning: normal", "")]
    public void The_properties_of_a_font_ask_for_its_features(string style, string features)
    {
        var asked = TextFont.Of(new Style.StyleBench().Resolve(style).Font).Features.ForShaper;

        string.Join(' ', asked.Select(feature => $"{feature.Tag}={feature.Value}").Order(StringComparer.Ordinal)).Should().Be(features);
    }

    /// <summary>More styles than are kept: the first is made again, and gives the same.</summary>
    [Fact]
    public void A_document_of_styles_without_end_is_shaped()
    {
        using var bench = new ShapingBench();
        (string, string, string)[] parts = [.. Enumerable.Range(0, 1030).Select(static i => ("a", $"font-size: {i + 1}px", ""))];

        bench.Shape(false, parts).Select(static run => run.Size).Should().Equal(Enumerable.Range(1, 1030).Select(static size => (double)size));
        bench.Shaper.Kept.Styles.Should().BeLessThanOrEqualTo(TextShaper.MostStyles);
    }

    [Fact]
    public void A_text_of_families_without_end_keeps_few_ways_to_choose_a_face()
    {
        using var bench = new ShapingBench();
        (string, string, string)[] parts = [.. Enumerable.Range(0, 100).Select(static i => ("a", $"font-family: 'None{i}', 'Noto Sans'", ""))];

        bench.Shape(false, parts);

        bench.Shaper.Kept.Resolvers.Should().BeLessThanOrEqualTo(TextShaper.MostResolvers);
    }

    [Fact]
    public void A_style_that_sets_features_without_end_sets_the_first()
    {
        var features = FontFeatures.Of([.. Enumerable.Range(0, 1000).Select(i => new FontFeature((uint)i, 1)), new FontFeature(0, 7)]);

        features.ForShaper.Should().HaveCount(128);
        (features.ForShaper[0].Value, (uint)features.ForShaper[^1].Tag).Should().Be((7, 127u));
    }

    [Fact]
    public void The_ways_of_shaping_kept_for_a_face_are_few_whatever_a_document_asks_for()
    {
        var (font, source) = ((PdfFontFace?)null, (IFontProgramSource)ShapingBench.Fonts);
        font = ShapingBench.Shape("a", "font-family: 'Noto Sans'")[0].Shaped.Run.Face;
        using var face = new ShapedFace(font, source.Open(font), ShapingLimit.Default);
        using var buffer = new HarfBuzzSharp.Buffer();
        int[] first = [];

        for (var i = 0; i < ShapedFace.MostPlans + 10; i++)
        {
            var settings = new ShapeSettings(font, FontFeatures.Of([new(FontFeature.TagOf("ss99"), (uint)i)]), 1, "", false);
            var ids = face.Shape(buffer, new ShapeQuery("office", 0, 6) { Settings = settings }).Run.Glyphs.ToArray().Select(glyph => glyph.Id).ToArray();
            first = i == 0 ? ids : first;
            ids.Should().Equal(first);
            face.PlanCount.Should().Be((i % ShapedFace.MostPlans) + 1);
        }
    }

    /// <summary>A font that does not say where its marks go has them placed by the boxes of its letters, here more than are kept.</summary>
    [Fact]
    public void The_boxes_kept_for_a_face_are_few_whatever_letters_a_document_has()
    {
        const int OfText = 1000;
        const int Texts = 6;
        byte[][] glyphs = [.. Enumerable.Range(0, (OfText * Texts) + 2).Select(static glyph => FontFile.Simple(0, 0, 400, 500 + (glyph % 300)))];
        var file = FontFile.Font(hasLongOffsets: true, glyphs)
            .With("hmtx", [.. glyphs.SelectMany(static _ => FontFile.Words(500, 0))]).With("hhea", FontFile.Hhea(glyphs.Length))
            .With("cmap", FontFile.Cmap((3, 10, FontFile.Groups(12, null, (0x0301, 0x0301, 1), (0x4E00, 0x4E00 + (OfText * Texts) - 1, 2))))).ToArray();
        var fonts = new PdfFontRegistry(builder => builder.AddFont(file));
        using var bench = new ShapingBench(fonts);
        var font = bench.Shape(false, ("\u4E00", "font-family: Test", ""))[0].Shaped.Run.Face;
        using var face = new ShapedFace(font, ((IFontProgramSource)fonts).Open(font), ShapingLimit.Default);
        using var buffer = new HarfBuzzSharp.Buffer();

        var first = Shape(0);

        for (var text = 1; text < Texts; text++)
        {
            Shape(text);
            face.BoxCount.Should().BeInRange(OfText, ShapedFace.MostBoxes + OfText + 1);
        }

        Shape(0).Should().Equal(first).And.Contain(static glyph => glyph.OffsetY != 0);

        PdfGlyph[] Shape(int text)
        {
            var letters = string.Concat(Enumerable.Range(0x4E00 + (text * OfText), OfText).Select(static letter => $"{(char)letter}\u0301"));

            return face.Shape(buffer, new ShapeQuery(letters, 0, letters.Length) { Settings = new ShapeSettings(font, FontFeatures.None, (byte)UnicodeScript.NumberOf("Hani"), "", false) }).Run.Glyphs.ToArray();
        }
    }

    [Theory]
    [InlineData(600, 350, 0.6, 0.35)]
    [InlineData(1000, 1000, 1, 1)]
    [InlineData(250, 0, 0.25, 0)]
    [InlineData(249, 350, 0.65, 0.45)]
    [InlineData(1001, 350, 0.65, 0.45)]
    [InlineData(600, -1, 0.65, 0.45)]
    [InlineData(600, 1001, 0.65, 0.45)]
    public void The_place_of_a_superior_character_is_the_font_s_where_it_makes_sense(int size, int offset, double scale, double rise)
    {
        var font = TestFonts.Read(TestFonts.NotoSansLatin).ToArray();
        var (at, _) = LayoutTables.Find(font, "OS/2");
        System.Buffers.Binary.BinaryPrimitives.WriteInt16BigEndian(font.AsSpan(at + 20), (short)size);
        System.Buffers.Binary.BinaryPrimitives.WriteInt16BigEndian(font.AsSpan(at + 24), (short)offset);

        var run = Position(font, "super");

        (run.Size, run.Rise).Should().Be((100 * scale, 100 * rise));
    }

    [Fact]
    public void A_font_that_does_not_say_where_its_inferior_characters_are_has_them_where_most_do()
    {
        var font = TestFonts.Read(TestFonts.NotoSansLatin).ToArray();

        var run = Position(LayoutTables.With(font, "OS/2", font.AsSpan(LayoutTables.Find(font, "OS/2").Offset, 20).ToArray()), "sub", "ab");

        (run.Size, run.Rise).Should().Be((65, -15));
    }

    private static TextRun Position(byte[] font, string position, string text = "a")
    {
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(font)));

        return bench.Shape(false, (text, $"font-family: 'Noto Sans'; font-size: 100px; font-variant-position: {position}", "")).Should().ContainSingle().Subject;
    }
}
