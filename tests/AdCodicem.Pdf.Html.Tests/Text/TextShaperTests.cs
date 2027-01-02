using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Html.Tests.Style;
using AdCodicem.Pdf.Html.Text;

namespace AdCodicem.Pdf.Html.Tests.Text;

public sealed class TextShaperTests
{
    private const string Noto = "font-family: 'Noto Sans'";
    private const string Arabic = "font-family: 'Noto Sans Arabic'";

    public static TheoryData<int> ReferenceRuns => [.. Enumerable.Range(0, new ShapedRuns().Runs.Count)];

    [Theory]
    [MemberData(nameof(ReferenceRuns))]
    public void A_text_has_the_glyphs_harfbuzz_gives_it_by_another_way(int index)
    {
        var expected = new ShapedRuns().Runs[index];
        var fonts = new PdfFontRegistry(builder => builder.AddFont(TestFonts.PathOf(FileOf(expected.Face))));
        using var bench = new ShapingBench(fonts);

        var run = bench.Shape(false, (expected.Text, $"font-family: '{expected.Face.Family}'", "")).Should().ContainSingle().Subject;

        run.Shaped.Run.Glyphs.ToArray().Should().Equal(expected.Glyphs.ToArray());

        static string FileOf(PdfFontFace face) => face.GlyphCount switch { 361 => TestFonts.NotoSansLatin, 453 => TestFonts.NotoSansCjk, 3780 => TestFonts.Stix, _ => TestFonts.NotoSans };
    }

    [Fact]
    public void A_ligature_is_one_glyph_for_its_letters()
    {
        var run = ShapingBench.Shape("office", Noto).Should().ContainSingle().Subject;

        run.Shaped.Run.Glyphs.Length.Should().Be(4);
        run.Shaped.ClusterCount.Should().Be(4);
    }

    [Theory]
    [InlineData("letter-spacing: 1px")]
    [InlineData("letter-spacing: -0.5px")]
    [InlineData("letter-spacing: 10%")]
    [InlineData("letter-spacing: calc(1px + 1%)")]
    [InlineData("letter-spacing: 1px; font-variant-ligatures: common-ligatures")]
    [InlineData("font-variant-ligatures: none")]
    [InlineData("font-variant-ligatures: no-common-ligatures")]
    [InlineData("font-feature-settings: 'liga' off")]
    [InlineData("font-feature-settings: 'liga' 0, 'dlig' on")]
    [InlineData("font-feature-settings: 'liga', 'liga' 0")]
    public void Letters_apart_make_no_ligature(string style) =>
        ShapingBench.Shape("office", $"{Noto}; {style}").Should().ContainSingle().Which.Shaped.Run.Glyphs.Length.Should().Be(6);

    [Theory]
    [InlineData("letter-spacing: 0")]
    [InlineData("letter-spacing: normal; font-variant-ligatures: common-ligatures")]
    [InlineData("letter-spacing: 1px; font-feature-settings: 'liga'")]
    [InlineData("font-variant-ligatures: none; font-feature-settings: 'liga' 1")]
    public void A_ligature_is_made_where_the_style_lets_it(string style) =>
        ShapingBench.Shape("office", $"{Noto}; {style}").Should().ContainSingle().Which.Shaped.Run.Glyphs.Length.Should().Be(4);

    [Fact]
    public void Kerning_brings_letters_together_unless_the_style_says_not_to()
    {
        var kerned = ShapingBench.Shape("AVATAR", Noto)[0];
        var apart = ShapingBench.Shape("AVATAR", $"{Noto}; font-kerning: none")[0];

        kerned.Width.Should().BeLessThan(apart.Width);
        ShapingBench.Ids(kerned).Should().Equal(ShapingBench.Ids(apart));
    }

    [Theory]
    [InlineData("tabular-nums", "1", "0")]
    [InlineData("oldstyle-nums", "0123", null)]
    [InlineData("slashed-zero", "0", null)]
    [InlineData("diagonal-fractions", "1/2", null)]
    [InlineData("ordinal", "2a", null)]
    public void Digits_take_the_form_the_style_asks_for(string variant, string digits, string? asWideAs)
    {
        var plain = ShapingBench.Shape(digits, $"{Noto}; font-variant-numeric: proportional-nums")[0];
        var drawn = ShapingBench.Shape(digits, $"{Noto}; font-variant-numeric: {variant}")[0];

        ShapingBench.Ids(drawn).Should().NotEqual(ShapingBench.Ids(plain));

        if (asWideAs is not null)
        {
            drawn.Width.Should().Be(ShapingBench.Shape(asWideAs, $"{Noto}; font-variant-numeric: {variant}")[0].Width);
        }
    }

    [Fact]
    public void Spacing_is_added_after_each_letter_and_each_space()
    {
        var plain = ShapingBench.Shape("a b\u00A0c", $"{Noto}; font-size: 10px; font-variant-ligatures: none")[0];
        var spaced = ShapingBench.Shape("a b\u00A0c", $"{Noto}; font-size: 10px; letter-spacing: 1px; word-spacing: 3px")[0];

        spaced.Width.Should().BeApproximately(plain.Width + 5 + 6, 1e-9);
        ShapingBench.Shape("abc", $"{Noto}; font-size: 10px; word-spacing: 30%")[0].Width.Should().Be(ShapingBench.Shape("abc", $"{Noto}; font-size: 10px")[0].Width);
    }

    [Fact]
    public void Letters_that_join_are_not_set_apart()
    {
        var run = ShapingBench.Shape("\u0641\u0627\u062A\u0648\u0631\u0629", $"{Arabic}; letter-spacing: 5px", isRightToLeft: true).Should().ContainSingle().Subject;

        run.LetterSpacing.Should().Be(0);
    }

    [Fact]
    public void Arabic_letters_join_and_go_from_right_to_left()
    {
        var word = ShapingBench.Shape("\u0628\u0628\u0628", Arabic, isRightToLeft: true).Should().ContainSingle().Subject;
        var letter = ShapingBench.Shape("\u0628", Arabic, isRightToLeft: true)[0];

        word.Level.Should().Be(1);
        word.Shaped.Run.Glyphs.ToArray().Select(glyph => glyph.Cluster).Distinct().Should().Equal(2, 1, 0);
        ShapingBench.Ids(word).Should().NotContain(ShapingBench.Ids(letter)[0]);
    }

    [Fact]
    public void A_letter_joins_the_one_of_another_size_beside_it()
    {
        using var bench = new ShapingBench();
        var whole = ShapingBench.Ids(bench.Shape(true, ("\u0628\u0628", Arabic, ""))[0]);
        var parted = bench.Shape(true, ("\u0628", Arabic, ""), ("\u0628", $"{Arabic}; font-size: 30px", ""));
        var alone = bench.Shape(true, ("\u0628", Arabic, ""), (" \u0628", $"{Arabic}; font-size: 30px", ""));

        parted.Should().HaveCount(2);
        ShapingBench.Ids(parted[1]).Concat(ShapingBench.Ids(parted[0])).Should().Equal(whole);
        ShapingBench.Ids(alone[0]).Should().NotEqual(ShapingBench.Ids(parted[0]));
    }

    /// <summary>What a text goes on with is not known where a part of it is shaped, and is where that is cut.</summary>
    [Fact]
    public void A_part_that_is_cut_joins_what_comes_after_it()
    {
        using var bench = new ShapingBench();
        var runs = new List<TextRun>();
        var text = new string('\u0628', 4);
        byte[] levels = [1, 1, 1, 1];
        var whole = ShapingBench.Ids(ShapingBench.Shape(text, Arabic, isRightToLeft: true)[0]);
        bench.Shaper.Shape(text.AsMemory(), levels, [new TextPart(3, new StyleBench().Resolve(Arabic), "")], runs, TestContext.Current.CancellationToken);

        ShapingBench.Ids(bench.Shaper.Cut(text, runs[0], 1, 3)).Should().Equal(whole[1..3]);
    }

    [Fact]
    public void A_change_of_color_parts_no_ligature_and_a_change_of_font_or_of_language_does()
    {
        using var bench = new ShapingBench();

        bench.Shape(false, ("of", Noto, "en"), ("fice", $"{Noto}; color: red; line-height: 3", "en")).Should().ContainSingle().Which.Shaped.Run.Glyphs.Length.Should().Be(4);
        bench.Shape(false, ("of", Noto, "en"), ("fice", $"{Noto}; font-size: 20px", "en")).Should().HaveCount(2);
        bench.Shape(false, ("of", Noto, "en"), ("fice", Noto, "fr")).Should().HaveCount(2);
        bench.Shape(false, ("", Noto, "en"), ("office", Noto, "en"), ("", Noto, "fr")).Should().ContainSingle();
    }

    [Fact]
    public void A_line_cannot_end_within_a_kerning_without_the_text_being_shaped_again()
    {
        var shaped = ShapingBench.Shape("nn AV", Noto)[0].Shaped;

        shaped.IsUnsafeToBreakBefore(1).Should().BeFalse();
        shaped.IsUnsafeToBreakBefore(4).Should().BeTrue();
    }

    [Fact]
    public void What_a_font_lacks_is_drawn_by_another()
    {
        var runs = ShapingBench.Shape("abc \u6771\u4EAC \u0628", "font-family: 'Noto Sans', serif");

        runs.Select(run => run.Shaped.Run.Face.Family!.ToString()).Should().Equal("Noto Sans", "Noto Sans CJK JP", "Noto Sans Arabic");
        runs.Should().AllSatisfy(run => run.IsMissing.Should().BeFalse());
        runs.Select(run => run.IsFallback).Should().Equal(false, true, true);
    }

    [Fact]
    public void What_every_font_lacks_is_a_run_of_its_own()
    {
        var runs = ShapingBench.Shape("a\u1234b", $"{Noto}; font-variant-caps: small-caps; font-variant-position: super");

        runs.Select(run => run.IsMissing).Should().Equal(false, true, false);
        ShapingBench.Ids(runs[1]).Should().Equal(0);
    }

    [Fact]
    public void A_text_is_parted_where_its_script_or_its_direction_changes()
    {
        ShapingBench.Shape("abc \u0416\u0443\u043A\u043E\u0432, \u0391\u03B8\u03AE\u03BD\u03B1", Noto).Select(run => run.Start).Should().Equal(0, 4, 11);
        ShapingBench.Shape("abc \u05D0\u05D1 12", "font-family: serif", isRightToLeft: true).Select(run => (run.Start, (int)run.Level)).Should().Equal((0, 2), (3, 1), (4, 1), (7, 2));
    }

    [Fact]
    public void A_tab_and_the_end_of_a_line_are_as_a_space_until_the_layout_places_them()
    {
        var run = ShapingBench.Shape("a \t\nb", Noto).Should().ContainSingle().Subject;

        ShapingBench.Ids(run)[1..4].Should().AllBeEquivalentTo(ShapingBench.Ids(run)[1]).And.NotContain(0);
    }

    [Theory]
    [InlineData("small-caps", "Ab", "font-variant-caps: normal; font-feature-settings: 'smcp'")]
    [InlineData("all-small-caps", "Ab", "font-feature-settings: 'smcp', 'c2sc'")]
    [InlineData("petite-caps", "Ab", "font-feature-settings: 'smcp'")]
    [InlineData("all-petite-caps", "Ab", "font-feature-settings: 'smcp', 'c2sc'")]
    [InlineData("unicase", "Ab", "font-feature-settings: 'c2sc'")]
    [InlineData("small-caps", "AB", "")]
    [InlineData("small-caps", "q\u0301", "font-feature-settings: 'smcp'")]
    [InlineData("titling-caps", "Ab", "")]
    public void Small_capitals_are_those_of_the_font_where_it_has_some(string capitals, string text, string same)
    {
        var run = ShapingBench.Shape(text, $"{Noto}; font-variant-caps: {capitals}").Should().ContainSingle().Subject;

        ShapingBench.Ids(run).Should().Equal(ShapingBench.Ids(ShapingBench.Shape(text, $"{Noto}; {same}")[0]));
        (run.Imitations, run.Size).Should().Be((GlyphImitations.None, 16));
    }

    [Theory]
    [InlineData("small-caps", "Ab 1", "A|b!| 1")]
    [InlineData("all-small-caps", "Ab 1", "Ab!| 1")]
    [InlineData("petite-caps", "aB", "a!|B")]
    [InlineData("all-petite-caps", "aB", "aB!")]
    [InlineData("unicase", "aB", "a|B!")]
    [InlineData("small-caps", "e\u0301E", "e\u0301!|E")]
    public void Small_capitals_are_imitated_by_smaller_ones_where_the_font_has_none(string capitals, string text, string parts)
    {
        var runs = ShapingBench.Shape(text, $"font-family: serif; font-size: 10px; font-variant-caps: {capitals}");

        string.Join('|', runs.Select(run => run.Shaped.Run.Text + (run.Imitations == GlyphImitations.SmallCapitals ? "!" : ""))).Should().Be(parts);
        runs.Should().AllSatisfy(run => run.Size.Should().BeApproximately(run.Imitations == GlyphImitations.None ? 10 : 7, 1e-9));
    }

    [Theory]
    [InlineData("ab\u00DFi", "fr", "ABSSI")]
    [InlineData("i", "tr", "\u0130")]
    [InlineData("\u0131\u015F\u0131k", "tr", "I\u015EIK")]
    [InlineData("\uFB01n", "", "FIN")]
    [InlineData("\uFB02at", "", "FLAT")]
    [InlineData("i", "az-Latn", "\u0130")]
    public void The_letters_of_imitated_small_capitals_are_capitals_and_the_text_is_as_written(string text, string language, string capitals)
    {
        var run = ShapingBench.Shape(text, "font-family: serif; font-variant-caps: small-caps", language).Should().ContainSingle().Subject;

        ShapingBench.Ids(run).Should().Equal(ShapingBench.Ids(ShapingBench.Shape(capitals, "font-family: serif")[0]));
        run.Shaped.ClusterCount.Should().Be(text.Length);
    }

    [Fact]
    public void A_letter_whose_capital_the_font_lacks_stays_as_it_is()
    {
        // U+0250, a turned a, has a capital Liberation does not.
        var runs = ShapingBench.Shape("\u0250b", "font-family: serif; font-variant-caps: small-caps");

        runs.Select(run => run.Imitations).Should().Equal(GlyphImitations.None, GlyphImitations.SmallCapitals);
        ShapingBench.Ids(runs[0]).Should().NotContain(0);
    }

    [Fact]
    public void Superiors_and_small_capitals_of_the_font_are_drawn_together()
    {
        // Noto Sans has a superior two and a small capital a, and no small capital of a digit.
        var both = ShapingBench.Shape("2", $"{Noto}; font-variant: small-caps super")[0];

        both.Should().BeEquivalentTo(ShapingBench.Shape("2", $"{Noto}; font-variant-position: super")[0], options => options.Including(run => run.Size).Including(run => run.Imitations));
        ShapingBench.Ids(both).Should().Equal(ShapingBench.Ids(ShapingBench.Shape("2", $"{Noto}; font-feature-settings: 'sups', 'smcp'")[0])).And.NotEqual(ShapingBench.Ids(ShapingBench.Shape("2", Noto)[0]));
    }

    [Fact]
    public void A_superior_character_is_the_font_s_where_it_has_each()
    {
        var own = ShapingBench.Shape("4", "font-family: serif; font-variant-position: super").Should().ContainSingle().Subject;
        // Liberation has superior digits from 4 on alone.
        var imitated = ShapingBench.Shape("42", "font-family: serif; font-size: 20px; font-variant-position: super").Should().ContainSingle().Subject;
        var inferior = ShapingBench.Shape("@", "font-family: serif; font-size: 20px; font-variant-position: sub").Should().ContainSingle().Subject;

        ShapingBench.Ids(own).Should().NotEqual(ShapingBench.Ids(ShapingBench.Shape("4", "font-family: serif")[0]));
        (own.Size, own.Rise, own.Imitations).Should().Be((16, 0, GlyphImitations.None));
        (imitated.Size, imitated.Rise, imitated.Imitations).Should().Be((20 * 1331 / 2048d, 20 * 928 / 2048d, GlyphImitations.Position));
        (inferior.Size, inferior.Rise).Should().Be((20 * 1331 / 2048d, 20 * -293 / 2048d));
    }

    [Fact]
    public void A_bold_and_an_oblique_the_family_lacks_are_imitated()
    {
        ShapingBench.Shape("a", $"{Noto}; font: oblique bold 10px 'Noto Sans'")[0].Imitations.Should().Be(GlyphImitations.Bold | GlyphImitations.Oblique);
        ShapingBench.Shape("a", "font: italic bold 10px serif")[0].Imitations.Should().Be(GlyphImitations.None);
    }

    [Theory]
    [InlineData("font-synthesis-weight: none", GlyphImitations.Oblique | GlyphImitations.SmallCapitals | GlyphImitations.Position)]
    [InlineData("font-synthesis-style: none", GlyphImitations.Bold | GlyphImitations.SmallCapitals | GlyphImitations.Position)]
    [InlineData("font-synthesis-small-caps: none", GlyphImitations.Bold | GlyphImitations.Oblique | GlyphImitations.Position)]
    [InlineData("font-synthesis-position: none", GlyphImitations.Bold | GlyphImitations.Oblique | GlyphImitations.SmallCapitals)]
    [InlineData("font-synthesis: none", GlyphImitations.None)]
    internal void Nothing_is_imitated_that_the_style_refuses(string synthesis, GlyphImitations left)
    {
        var fonts = new PdfFontRegistry(builder => builder.AddFont(TestFonts.PathOf(TestFonts.NotoSansLatin)));
        using var bench = new ShapingBench(fonts);

        bench.Shape(false, ("a", $"font: oblique small-caps bold 10px 'Noto Sans'; font-variant-position: super; {synthesis}", "")).Should().ContainSingle()
            .Which.Imitations.Should().Be(left);
    }

    [Fact]
    public void A_text_too_long_to_be_shaped_at_once_is_cut_after_a_space_or_between_two_letters()
    {
        var words = string.Concat(Enumerable.Repeat("facture ", 1000));
        var letters = string.Concat(Enumerable.Repeat("e\u0301", 4097));
        var marks = "e" + new string('\u0301', 10_000);
        var pairs = "a" + string.Concat(Enumerable.Repeat("\U0001D167", 3000));
        var signs = "a" + string.Concat(Enumerable.Repeat("\U0001D54F", 3000));

        ShapingBench.Shape(words, Noto).Should().AllSatisfy(run => run.Shaped.Run.Text.Should().EndWith(" ")).And.HaveCount(2);
        ShapingBench.Shape(letters, Noto).Should().AllSatisfy(run => run.Shaped.Run.Text.Should().StartWith("e")).And.HaveCountGreaterThan(1);
        ShapingBench.Shape(marks, Noto).Should().AllSatisfy(run => run.Length.Should().BeLessThanOrEqualTo(TextShaper.MostShaped));
        ShapingBench.Shape(pairs, Noto).Should().AllSatisfy(run => char.IsLowSurrogate(run.Shaped.Run.Text[0]).Should().BeFalse());
        ShapingBench.Shape(signs, "font-family: STIX").Should().AllSatisfy(run => char.IsLowSurrogate(run.Shaped.Run.Text[0]).Should().BeFalse());
    }

    [Fact]
    public void An_empty_text_has_no_run()
    {
        ShapingBench.Shape("", Noto).Should().BeEmpty();
        ShapingBench.Shape("\u200B", Noto).Should().ContainSingle().Which.Width.Should().Be(0);
    }

    [Fact]
    public void A_text_is_shaped_once_for_a_face_a_language_and_features_whatever_its_size()
    {
        using var bench = new ShapingBench();
        var first = bench.Shape(false, ("Montant total", Noto, "fr"))[0].Shaped;

        bench.Shape(false, ("Montant total", $"{Noto}; font-size: 30px", "fr"))[0].Shaped.Should().BeSameAs(first);
        bench.Shape(false, ("Montant total", Noto, "fr-CA"))[0].Shaped.Should().BeSameAs(first);
        bench.Shape(false, ("Montant total", Noto, "de"))[0].Shaped.Should().NotBeSameAs(first);
        bench.Shape(false, ("Montant total", $"{Noto}; font-kerning: none", "fr"))[0].Shaped.Should().NotBeSameAs(first);
    }

    [Theory]
    [InlineData("inter\u00ADnational")]
    [InlineData("inter\u200Bnational")]
    [InlineData("inter\u200Cnational")]
    [InlineData("inter\u2060nation\u200D\u00ADal")]
    [InlineData("\uFEFFinternational\u00AD")]
    public void Letters_are_not_set_apart_by_what_shows_nothing(string text)
    {
        const string Spaced = "font: 20px 'Noto Sans'; letter-spacing: 4px; word-spacing: 3px";

        ShapingBench.Shape(text, Spaced).Sum(static run => run.Width).Should().BeApproximately(ShapingBench.Shape("international", Spaced).Sum(static run => run.Width), 0.02);
    }

    [Fact]
    public void A_word_as_long_as_is_shaped_at_once_is_not_cut() => ShapingBench.Shape(new string('a', TextShaper.MostShaped), "font-family: 'Noto Sans'").Should().ContainSingle();

    /// <summary>Letters join with those beside them, in another run too, and no farther than ten characters: what differs beyond has the glyphs found again.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(23)]
    public void The_glyphs_of_letters_that_join_depend_on_those_near_alone(int changed)
    {
        const string Near = "font-family: 'Noto Sans Arabic'";
        using var bench = new ShapingBench();
        var word = new string('\u0628', 24);
        var other = word.Remove(changed, 1).Insert(changed, "\u0633");

        foreach (var text in new[] { word, other })
        {
            bench.Shape(true, (text[..11], Near, ""), (text[11..13], $"{Near}; font-size: 30px; font-weight: 900", ""), (text[13..], Near, ""));
        }

        bench.Cache.Count.Should().Be(4);
    }

    [Fact]
    public void A_text_that_asks_for_every_font_keeps_few_open()
    {
        var font = TestFonts.Read(TestFonts.NotoSansLatin);
        var fonts = new PdfFontRegistry(builder =>
        {
            for (var i = 0; i < TextShaper.MostFaces + 8; i++)
            {
                var name = (PdfFontFamily)$"F{i}";
                builder.AddFont(font, options => options.KnownAs(name));
            }
        });
        using var bench = new ShapingBench(fonts);

        for (var i = 0; i < TextShaper.MostFaces + 8; i++)
        {
            bench.Shape(false, ("a", $"font-family: F{i}", "")).Should().ContainSingle().Which.Shaped.Run.Face.Family.Should().Be((PdfFontFamily)$"F{i}");
        }

        bench.Shaper.OpenFaces.Should().Be(TextShaper.MostFaces);
        bench.Shape(false, ("new", "font-family: F0", "")).Should().ContainSingle().Which.Shaped.Run.Glyphs.Length.Should().Be(3);
    }
}
