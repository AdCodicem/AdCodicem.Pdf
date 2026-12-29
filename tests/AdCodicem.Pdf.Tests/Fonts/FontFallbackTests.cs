using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>Which face draws each character of a text, and where a text changes faces.</summary>
public class FontFallbackTests
{
    private const string Cyrillic = "АБВабв";

    [Fact]
    public void The_families_of_the_style_are_looked_in_in_their_order()
    {
        var registry = RegistryOf(("B", "ab"), ("A", "a"));

        Runs(registry, "aba", "A", "B").Should().Equal(("a", "A"), ("b", "B"), ("a", "A"));
        Runs(registry, "aba", "Absent", "B").Should().Equal(("aba", "B"));
    }

    [Fact]
    public void A_character_the_families_lack_is_looked_for_in_those_of_its_script_then_in_every_font_registered()
    {
        var registry = new PdfFontRegistry(options => Add(options, ("Latin", "ab"), ("Any", "вé"), ("Russian", "вг"))
            .UseForScript(PdfScript.Cyrillic, (PdfFontFamily)"Absent", (PdfFontFamily)"Russian"));

        Runs(registry, "aвгé", "Latin").Should().Equal(("a", "Latin"), ("вг", "Russian"), ("é", "Any"));
        Runs(RegistryOf(("Latin", "ab"), ("Any", "вé"), ("Russian", "вг")), "aвг", "Latin").Should().Equal(("a", "Latin"), ("в", "Any"), ("г", "Russian"));
    }

    [Fact]
    public void A_family_fallen_back_on_gives_the_face_nearest_to_the_style()
    {
        var registry = new PdfFontRegistry(options => options
            .AddFont(FaceFile.Of("Latin", "a").ToArray())
            .AddFont(FaceFile.Of("Other", "вг").ToArray())
            .AddFont(FaceFile.Of("Other", "в", 700).ToArray()));

        var runs = registry.Resolve("вг", Asking("Latin") with { Weight = PdfFontWeight.Bold });

        // The bold face lacks the second letter, which the regular one has: it is drawn thicker.
        runs.Should().Equal(new PdfFontRun(registry.Faces[2], ..1), new PdfFontRun(registry.Faces[1], 1..2, SynthesizesBold: true));
    }

    [Theory]
    [InlineData("a в, г. a", "a |в, г. |a")]
    [InlineData("в-в", "в-в")]
    [InlineData(", в", ", |в")]
    [InlineData("«в»", "«|в»")]
    [InlineData("в1a", "в|1a")]
    public void What_every_script_shares_stays_with_what_comes_before_it_where_that_face_has_it(string text, string expected)
    {
        var registry = RegistryOf(("Latin", "a ,.-1«»"), ("Russian", "вг ,.-»"));

        Runs(registry, text, "Latin").Select(run => run.Text).Should().Equal(expected.Split('|'));
    }

    [Theory]
    [InlineData("a✓ 12, a", "a|✓| 12, a")]
    [InlineData("✓ 12", "✓| 12")]
    [InlineData("в✓ ,1", "в|✓| ,|1")]
    [InlineData("a\uF0B7 1", "a|\uF0B7| 1")]
    [InlineData("1‑2", "1|‑|2")]
    public void A_sign_of_another_font_takes_nothing_after_it_along(string text, string expected)
    {
        // The font of the signs has the figures too, which are the text's.
        var registry = RegistryOf(("Latin", "a ,.-12"), ("Russian", "вг ,"), ("Signs", "✓‑\uF0B7 ,12"));

        Runs(registry, text, "Latin").Select(run => run.Text).Should().Equal(expected.Split('|'));
    }

    [Fact]
    public void A_bracket_no_script_before_it_shares_goes_with_the_letters_after_it()
    {
        // Han comes after Hangul where the scripts that share the bracket are gone through.
        var registry = new PdfFontRegistry(options => options
            .AddFont(FaceFile.Of("Latin", "a ").ToArray())
            .AddFont(FaceFile.Of("Korean", "한「」 ").ToArray())
            .AddFont(FaceFile.Of("Japanese", "日「」 ").ToArray())
            .UseForScript(PdfScript.Hangul, (PdfFontFamily)"Korean")
            .UseForScript(PdfScript.Han, (PdfFontFamily)"Japanese"));

        Runs(registry, "a 「日」 a 「한」 a 「", "Latin").Should().Equal(
            ("a ", "Latin"), ("「日」 ", "Japanese"), ("a ", "Latin"), ("「한」 ", "Korean"), ("a ", "Latin"), ("「", "Korean"));
    }

    [Fact]
    public void A_bracket_the_script_before_it_shares_stays_with_that_script()
    {
        var registry = new PdfFontRegistry(options => options
            .AddFont(FaceFile.Of("Korean", "한「").ToArray())
            .AddFont(FaceFile.Of("Letters", "日").ToArray())
            .AddFont(FaceFile.Of("Brackets", "「").ToArray())
            .UseForScript(PdfScript.Han, (PdfFontFamily)"Letters", (PdfFontFamily)"Brackets"));

        Runs(registry, "日「한", "Letters").Should().Equal(("日", "Letters"), ("「", "Brackets"), ("한", "Korean"));
    }

    [Fact]
    public void A_family_is_fallen_back_on_in_the_place_of_the_first_font_that_is_its_own()
    {
        // The first font answers to the last's name as well, in French.
        var registry = new PdfFontRegistry(options => options
            .AddFont(FaceFile.Of("One", "a", selection: 0x20, style: 1).With("name", FontFile.Name((3, 1, 0x409, 1, "One"), (3, 1, 0x40C, 1, "Three"))).ToArray())
            .AddFont(FaceFile.Of("Two", "ж").ToArray())
            .AddFont(FaceFile.Of("Three", "ж").ToArray()));

        registry.Faces[0].FamilyNames.Should().Equal((PdfFontFamily)"One", (PdfFontFamily)"Three");
        Runs(registry, "ж", "One").Should().Equal(("ж", "Two"));
    }

    [Fact]
    public void A_letter_found_alone_says_nothing_of_it_with_a_mark()
    {
        var registry = RegistryOf(("Asked", "a"), ("Letters", "ж"), ("Marked", "ж\u0301"));

        Runs(registry, "жж\u0301", "Asked").Should().Equal(("ж", "Letters"), ("ж\u0301", "Marked"));
    }

    [Fact]
    public void Brackets_without_number_are_read_past_once()
    {
        // Read past again for each, a million of them would take hours.
        var registry = RegistryOf(("Latin", "a"), ("Han", "「日"));
        var brackets = new string('「', 1_000_000);

        Runs(registry, "a" + brackets + "日", "Latin").Should().Equal(("a", "Latin"), (brackets + "日", "Han"));
    }

    [Fact]
    public void A_sign_that_opens_a_text_goes_with_the_letters_after_it()
    {
        var registry = RegistryOf(("Latin", "a1"), ("Han", "「日」"), ("Hangul", "「한」"));

        Runs(registry, "「한」", "Latin").Should().Equal(("「한」", "Hangul"));
        Runs(registry, "「1한」", "Latin").Should().Equal(("「", "Hangul"), ("1", "Latin"), ("한」", "Hangul"));
        Runs(registry, "「1", "Latin").Should().Equal(("「", "Han"), ("1", "Latin"));

        // The letter after it has no face at all, and the sign has.
        Runs(registry, "「ж", "Latin").Should().Equal(("「", "Han"), ("ж", "Latin"));
    }

    [Theory]
    [InlineData("c\u030C", "č")]
    [InlineData("\u0438\u0306", "й")]
    [InlineData("e\u0302\u0301", "ế")]
    [InlineData("\u00EA\u0301", "ế")]
    [InlineData("\u00EA\u0323", "ệ")]
    [InlineData("\u1112\u1161\u11AB", "한")]
    [InlineData("\u304B\u3099", "が")]
    [InlineData("\uF900", "\u8C48")]
    public void A_letter_written_in_parts_is_drawn_by_a_font_that_has_it_whole(string text, string whole)
    {
        var registry = RegistryOf(("Whole", "a" + whole), ("Parts", string.Concat(text.EnumerateRunes().Distinct())));

        Runs(registry, text, "Whole").Should().Equal((text, "Whole"));
        registry.Measure(text, InFamily("Whole")).Should().Be(registry.Measure(whole, InFamily("Whole")));

        // One that has the parts alone draws them.
        Runs(registry, text, "Parts").Should().Equal((text, "Parts"));
    }

    [Fact]
    public void A_character_equal_to_another_is_drawn_as_it_is_where_the_font_has_both()
    {
        var registry = RegistryOf(("Both", "a\u00C5bcd\u212B"));

        registry.Measure("\u212B", InFamily("Both")).Should().NotBe(registry.Measure("\u00C5", InFamily("Both")));

        // A way of drawing it asked for is of the character as it is.
        registry.Measure("\u212B\uFE00", InFamily("Both")).Should().Be(registry.Measure("\u212B", InFamily("Both")));
    }

    [Fact]
    public void An_accent_stays_with_its_letter_whatever_the_first_face_has()
    {
        // The first face has the letter, and not the mark on it: a mark of another font would not stand on it.
        var registry = RegistryOf(("Latin", "ax"), ("Marks", "x\u0323"));

        Runs(registry, "ax\u0323a", "Latin").Should().Equal(("a", "Latin"), ("x\u0323", "Marks"), ("a", "Latin"));
    }

    [Fact]
    public void A_letter_and_its_accent_are_drawn_from_a_face_that_has_them_as_one_character()
    {
        var registry = RegistryOf(("Latin", "e\u00E9\u00C5"), ("Marks", "eA\u0301\u030A\u212B"));

        Runs(registry, "e\u0301A\u030A\u212B", "Latin").Should().Equal(("e\u0301A\u030A\u212B", "Latin"));
        registry.Measure("e\u0301", InFamily("Latin")).Should().Be(registry.Measure("\u00E9", InFamily("Latin")));
    }

    [Fact]
    public void A_character_a_few_scripts_share_is_looked_for_as_one_of_the_text_s_then_as_one_of_theirs()
    {
        // The mark that lengthens a vowel is of the two syllabaries, and the corner bracket of six scripts.
        var registry = new PdfFontRegistry(options => Add(options, ("Latin", "a"), ("Any", "ー「"), ("Hiragana", "あー"), ("Katakana", "アー「"))
            .UseForScript(PdfScript.Hiragana, (PdfFontFamily)"Hiragana")
            .UseForScript(PdfScript.Katakana, (PdfFontFamily)"Katakana"));

        Runs(registry, "aー", "Latin").Should().Equal(("a", "Latin"), ("ー", "Hiragana"));
        Runs(registry, "アaー", "Latin").Should().Equal(("ア", "Katakana"), ("a", "Latin"), ("ー", "Hiragana"));
        Runs(registry, "あ「", "Latin").Should().Equal(("あ", "Hiragana"), ("「", "Katakana"));
        Runs(registry, "「", "Latin").Should().Equal(("「", "Katakana"));
    }

    [Fact]
    public void A_character_every_script_shares_is_looked_for_as_one_of_the_text_s()
    {
        var registry = new PdfFontRegistry(options => Add(options, ("Latin", "a"), ("Any", "в№"), ("Russian", "№"))
            .UseForScript(PdfScript.Cyrillic, (PdfFontFamily)"Russian"));

        Runs(registry, "a№", "Latin").Should().Equal(("a", "Latin"), ("№", "Any"));

        var spread = new PdfFontRegistry(options => Add(options, ("Latin", "a"), ("Letters", "в"), ("Any", "№"), ("Russian", "№"))
            .UseForScript(PdfScript.Cyrillic, (PdfFontFamily)"Russian"));
        Runs(spread, "в№", "Latin").Should().Equal(("в", "Letters"), ("№", "Russian"));
    }

    [Fact]
    public void What_shows_nothing_is_looked_up_in_no_face_and_goes_with_what_comes_before_it()
    {
        var registry = RegistryOf(("Latin", "ab"), ("Russian", "в\u200D\u00AD\uFE0F"));

        Runs(registry, "a\u00ADb\u200D", "Latin").Should().Equal(("a\u00ADb\u200D", "Latin"));
        Runs(registry, "в\u00ADa", "Latin").Should().Equal(("в\u00AD", "Russian"), ("a", "Latin"));
        Runs(registry, "\uFEFF\u00ADв", "Latin").Should().Equal(("\uFEFF\u00ADв", "Russian"));
        Runs(registry, "\uFEFF", "Latin").Should().Equal(("\uFEFF", "Latin"));
    }

    [Fact]
    public void A_space_of_any_width_a_tab_and_a_line_break_need_no_more_than_a_space()
    {
        var registry = RegistryOf(("Latin", "a "), ("Spaces", "\u202F\u2009\u00A0\t\n\u3000 "));

        Runs(registry, "a\u202F\u2009\u00A0\t\r\n\u3000a", "Latin").Should().ContainSingle().Which.Font.Should().Be("Latin");
        Runs(RegistryOf(("Latin", "a"), ("Spaces", " ")), "a\u202Fa\ta", "Latin")
            .Should().Equal(("a", "Latin"), ("\u202F", "Spaces"), ("a", "Latin"), ("\t", "Spaces"), ("a", "Latin"));
    }

    [Fact]
    public void A_character_no_face_has_is_missing_from_the_first_face_the_style_asks_for()
    {
        var registry = RegistryOf(("Other", "b"), ("Latin", "a "));

        var runs = registry.Resolve("bжж\u00AD \uD800a", Asking("Latin"));

        runs.Select(run => (run.Face.Family!.Value.Value, run.Range, run.IsMissing)).Should().Equal(
            ("Other", ..1, false), ("Latin", 1..4, true), ("Latin", 4..5, false), ("Latin", 5..6, true), ("Latin", 6..7, false));
        registry.Resolve("ж", Asking("Absent"))[0].Face.Should().BeSameAs(registry.Faces[0]);
    }

    [Fact]
    public void A_character_past_the_first_plane_and_an_emoji_with_its_modifiers_are_one()
    {
        var registry = RegistryOf(("Latin", "a\U0001F468"), ("Emoji", "\U0001F468\U0001F469\U0001F3FD"), ("Math", "\U0001D49C"));

        Runs(registry, "a\U0001D49Ca\U0001F468\U0001F3FD\u200D\U0001F469a", "Latin").Should().Equal(
            ("a", "Latin"), ("\U0001D49C", "Math"), ("a", "Latin"), ("\U0001F468\U0001F3FD\u200D\U0001F469", "Emoji"), ("a", "Latin"));
    }

    [Fact]
    public void A_generic_family_is_those_the_options_give_it_and_a_font_known_by_its_name_otherwise()
    {
        var registry = new PdfFontRegistry(options => Add(options, ("First", "a"), ("Second", "a"), ("Third", "a"))
            .AddFont(FaceFile.Of("Fourth", "a").ToArray(), font => font.KnownAs(PdfFontFamily.Monospace))
            .UseForSansSerif((PdfFontFamily)"Absent", (PdfFontFamily)"Second")
            .UseForSerif((PdfFontFamily)"Third"));

        Runs(registry, "a", "sans-serif").Should().Equal(("a", "Second"));
        Runs(registry, "a", "serif").Should().Equal(("a", "Third"));
        Runs(registry, "a", "monospace").Should().Equal(("a", "monospace"));
        registry.Resolve("a", PdfTextFont.OfFamily(PdfFontFamily.SansSerif))[0].Face.Should().BeSameAs(registry.Faces[1]);

        var mono = new PdfFontRegistry(options => Add(options, ("First", "a"), ("Second", "a")).UseForMonospace((PdfFontFamily)"Second"));
        Runs(mono, "a", "monospace").Should().Equal(("a", "Second"));
        Runs(mono, "a", "serif").Should().Equal(("a", "First"));
    }

    [Fact]
    public void A_font_of_symbols_draws_its_signs_for_the_letters_of_a_text_that_asks_for_it_and_for_no_other()
    {
        // Its codes are those of a byte at U+F000 above (#1255).
        var symbols = FaceFile.Of("Signs", string.Empty).With("cmap", FontFile.Cmap((3, 0, FaceFile.Characters("\uF020\uF041\uF0E9"))));
        var registry = new PdfFontRegistry(options => Add(options, ("Latin", "a1")).AddFont(symbols.ToArray()).AddFont(FaceFile.Of("Last", "A").ToArray()));

        registry.Faces[1].Coverage.Ranges.Should().Equal(
            new PdfCodePointRange(0x20, 0x20), new(0x41, 0x41), new(0xE9, 0xE9), new(0xF020, 0xF020), new(0xF041, 0xF041), new(0xF0E9, 0xF0E9));
        Runs(registry, "A \uF041a", "Signs").Should().Equal(("A \uF041", "Signs"), ("a", "Latin"));
        Runs(registry, "e\u0301", "Signs").Should().Equal(("e\u0301", "Signs"));
        registry.Measure("A", InFamily("Signs")).Should().Be(registry.Measure("\uF041", InFamily("Signs"))).And.BeApproximately(12 * 0.502, 1e-9);
        Runs(registry, "aA\uF0411", "Latin").Should().Equal(("a", "Latin"), ("A", "Last"), ("\uF041", "Signs"), ("1", "Latin"));
        registry.Resolve("ae\u0301", Asking("Latin"))[1].IsMissing.Should().BeTrue();
    }

    [Theory]
    [InlineData("A", "U+0041")]
    [InlineData("A\uF041", "U+0041")]
    public void A_letter_only_a_font_of_symbols_has_is_refused_as_missing(string text, string refused)
    {
        var symbols = FaceFile.Of("Signs", string.Empty).With("cmap", FontFile.Cmap((3, 0, FaceFile.Characters("\uF041"))));

        GeneratedText.Generate(
            document => FluentActions.Invoking(() => document.AddPage(PdfPageSize.A4).DrawText(text, 0, 0, InFamily("Latin"))).Should().Throw<ArgumentException>()
                .WithMessage($"No font registered has a glyph for {refused}, and*"),
            new PdfGenerationOptions { MissingCharacters = PdfMissingCharacterPolicy.Refuse },
            new PdfFontRegistry(options => Add(options, ("Latin", "a")).AddFont(symbols.ToArray())));
    }

    [Fact]
    public void The_runs_cover_any_text_once_in_order_each_character_by_a_face_that_has_it()
    {
        var registry = new PdfFontRegistry(options => options
            .AddFont(TestFonts.PathOf(TestFonts.NotoSansLatin))
            .AddFont(TestFonts.PathOf(TestFonts.NotoSansCjk))
            .AddFont(TestFonts.PathOf(TestFonts.NotoSans))
            .UseForScript(PdfScript.Han, (PdfFontFamily)"Noto Sans CJK JP"));
        var pieces = new[] { "a", " ", "é", "e\u0301", "漢", "字", "あ", "ー", "\u202F", "\u00AD", "Б", "б", "\uD83D", "\uDE00", "\U0001F600", "1", ",", "\r", "\n", "\t", "\u200D", "\uFE0F", "\u0301", "ا", "\0" };
        var texts = Gen.ListOf(Gen.Elements(pieces)).Select(string.Concat).Or(ArbMap.Default.GeneratorFor<string>().Select(text => text ?? string.Empty));

        Check.One(Config.QuickThrowOnFailure.WithMaxTest(2_000), Prop.ForAll(texts.ToArbitrary(), text =>
        {
            var runs = registry.Resolve(text, PdfTextFont.OfFamily(PdfFontFamily.SansSerif));
            var end = 0;

            foreach (var run in runs)
            {
                run.Range.Start.Value.Should().Be(end);
                end = run.Range.End.Value;
                end.Should().BeGreaterThan(run.Range.Start.Value);
                registry.Faces.Should().Contain(run.Face);

                if (run.IsMissing)
                {
                    // A missing character is one no face has, or on a letter no face has it on. What shows nothing goes with its neighbor.
                    foreach (var cluster in Clusters(text[run.Range]).Where(cluster => cluster.EnumerateRunes().Any(rune => !AdCodicem.Pdf.Unicode.UnicodeText.IsIgnorable(rune.Value))))
                    {
                        registry.Faces.Any(face => IsWholeIn(face, cluster)).Should().BeFalse($"no face has {string.Join(' ', cluster.EnumerateRunes().Select(rune => $"U+{rune.Value:X4}"))}");
                    }

                    continue;
                }

                foreach (var rune in text[run.Range].EnumerateRunes())
                {
                    (run.Face.Coverage.Covers(rune.Value) || IsDrawnOtherwise(rune.Value)).Should().BeTrue($"U+{rune.Value:X4} is in the face of its run");
                }
            }

            end.Should().Be(text.Length);
            double.IsFinite(registry.Measure(text, PdfTextStyle.Default)).Should().BeTrue();
        }));

        static IEnumerable<string> Clusters(string text)
        {
            for (var clusters = StringInfo.GetTextElementEnumerator(text); clusters.MoveNext();)
            {
                yield return clusters.GetTextElement();
            }
        }

        // Half a surrogate pair is no character, and no face has it, though it reads as U+FFFD.
        static bool IsWholeIn(PdfFontFace face, string cluster) =>
            Encoding.Unicode.GetString(Encoding.Unicode.GetBytes(cluster)) == cluster && cluster.EnumerateRunes().All(rune => face.Coverage.Covers(rune.Value) || AdCodicem.Pdf.Unicode.UnicodeText.IsIgnorable(rune.Value));

        static bool IsDrawnOtherwise(int rune) =>
            rune is '\t' or (>= '\n' and <= '\r') or 0x85 or 0x2028 or 0x2029 or 0x0301 || AdCodicem.Pdf.Unicode.UnicodeText.IsIgnorable(rune) || AdCodicem.Pdf.Unicode.UnicodeText.IsWhiteSpace(rune);
    }

    private static PdfTextStyle InFamily(params string[] families) => PdfTextStyle.Default with { Font = Asking(families) };

    private static PdfFamilyTextFont Asking(params string[] families) => new([.. families.Select(family => (PdfFontFamily)family)]);

    private static IEnumerable<(string Text, string Font)> Runs(PdfFontRegistry registry, string text, params string[] families) =>
        registry.Resolve(text, Asking(families)).Select(run => (text[run.Range], run.Face.Family!.Value.Value));

    private static PdfFontRegistry RegistryOf(params (string Family, string Characters)[] fonts) => new(options => Add(options, fonts));

    private static PdfFontRegistryOptionsBuilder Add(PdfFontRegistryOptionsBuilder options, params (string Family, string Characters)[] fonts) =>
        fonts.Aggregate(options, (builder, font) => builder.AddFont(FaceFile.Of(font.Family, font.Characters).ToArray()));
}
