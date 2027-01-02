using System.Diagnostics;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Html.Text;
using AdCodicem.Pdf.Tests.Fonts;

namespace AdCodicem.Pdf.Html.Tests.Text;

/// <summary>A font's tables of layout are read by native code: whatever they hold, a text has its glyphs, and no more than it may.</summary>
[Collection(nameof(HeldMemoryTests))]
public sealed class HostileFontShapingTests
{
    private const string Style = "font-family: 'Noto Sans'";

    private static readonly byte[] Font = TestFonts.Read(TestFonts.NotoSans).ToArray();

    /// <summary>The glyph of the letter a.</summary>
    private static readonly int Letter = ShapingBench.Ids(ShapingBench.Shape("a", Style)[0])[0];

    [Theory]
    [InlineData(64, 1, 64)]
    [InlineData(65, 1, 1)]
    [InlineData(32, 4, 128)]
    [InlineData(33, 4, 4)]
    public void A_font_that_draws_a_letter_by_more_glyphs_than_any_writing_needs_is_drawn_without_its_tables(int glyphs, int letters, int drawn)
    {
        var table = LayoutTables.Substitution(Letter, [.. Enumerable.Repeat(Letter + 1, glyphs)]);

        Shape(table, new string('a', letters)).Shaped.Run.Glyphs.Length.Should().Be(drawn);
    }

    [Fact]
    public void A_font_that_draws_a_text_by_nothing_is_drawn_without_its_tables()
    {
        var run = Shape(LayoutTables.Substitution(Letter), "aa");

        ShapingBench.Ids(run).Should().Equal(Letter, Letter);
        run.Width.Should().Be(ShapingBench.Shape("aa", Style)[0].Width);
    }

    [Fact]
    public void Glyphs_without_the_tables_go_from_right_to_left_where_the_text_does_and_keep_the_places_of_capitals()
    {
        var shaper = new PdfFontRegistry(builder => builder.AddFont(LayoutTables.With(Font, "GSUB", LayoutTables.Substitution(Letter + 1))));
        using var bench = new ShapingBench(shaper);

        bench.Shape(true, ("\u202Eb\u200Bb\u202C", Style, "")).Single(run => run.Shaped.Run.Text.Contains('b', StringComparison.Ordinal))
            .Shaped.Run.Glyphs.ToArray().Select(glyph => glyph.Cluster).Should().BeInDescendingOrder().And.HaveCount(2);

        var capital = ShapingBench.Ids(ShapingBench.Shape("S", Style)[0])[0];
        using var capitals = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(LayoutTables.With(Font, "GSUB", LayoutTables.Substitution(capital)))));

        capitals.Shape(false, ("\u00DF", $"{Style}; font-variant-caps: small-caps", ""))[0].Shaped.Run.Glyphs.ToArray()
            .Select(glyph => (glyph.Id, glyph.Cluster)).Should().Equal((capital, 0), (capital, 0));
    }

    /// <summary>Another text keeps the tables, whichever comes first: what a text is drawn by depends on nothing else, and its font is named where its glyphs are found again too.</summary>
    [Fact]
    public void A_font_is_named_and_the_text_it_misdraws_alone_is_shaped_without_its_tables()
    {
        var fonts = new PdfFontRegistry(builder => builder.AddFont(LayoutTables.With(Font, "GSUB", LayoutTables.Substitution(Letter))));
        var cache = new ShapeCache();
        using var first = new ShapingBench(fonts, cache);
        using var second = new ShapingBench(fonts, cache);

        var kerned = first.Shape(false, ("AV", Style, ""))[0].Width;
        first.Shaper.Unsound.Should().BeEmpty();
        first.Shape(false, ("a", Style, ""));
        first.Shape(false, ("AV", $"{Style}; font-size: 32px", ""))[0].Width.Should().Be(2 * kerned);
        kerned.Should().BeLessThan(ShapingBench.Shape("AV", $"{Style}; font-kerning: none")[0].Width);
        first.Shaper.Unsound.Should().Equal(fonts.Faces[0]);

        second.Shape(false, ("a", Style, ""));
        second.Shaper.Unsound.Should().Equal(fonts.Faces[0]);
    }

    [Theory]
    [InlineData(1, 20_000, 0, false)]
    [InlineData(14, 20_000, 0, true)]
    [InlineData(200, 20_000, 1_000_000, true)]
    [InlineData(1000, 20_000, 6_000_000, true)]
    public void A_font_whose_rules_share_their_bytes_to_make_work_without_end_is_shaped_without_its_tables(int lookups, int rules, int padding, bool isSetAside)
    {
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(LayoutTables.With(Font, "GSUB", LayoutTables.Context(Letter, lookups, rules, padding)))));
        var before = AdCodicem.Pdf.Tests.ThreadCpuTime.Used;

        bench.Shape(false, (new string('a', 1000), Style, "")).Should().HaveCount(isSetAside ? 1 : 2);

        (AdCodicem.Pdf.Tests.ThreadCpuTime.Used - before).Should().BeLessThan(TimeSpan.FromSeconds(5));
        bench.Shaper.OverLimit.Should().HaveCount(isSetAside ? 1 : 0);
    }

    /// <summary>One letter becomes two thousand glyphs, each tried against rules, and is a letter again at the end: nothing in what HarfBuzz gives back tells.</summary>
    [Theory]
    [InlineData(1, 1000, false)]
    [InlineData(11, 20_000, true)]
    public void A_font_that_has_a_letter_swell_on_its_way_is_stopped(int doublings, int rules, bool isSetAside)
    {
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(LayoutTables.With(Font, "GSUB", LayoutTables.Swelling(Letter, doublings, rules)))));
        var before = AdCodicem.Pdf.Tests.ThreadCpuTime.Used;

        ShapingBench.Ids(bench.Shape(false, ("a", Style, ""))[0]).Should().Equal(Letter);

        bench.Shaper.OverLimit.Should().HaveCount(isSetAside ? 1 : 0);
        (AdCodicem.Pdf.Tests.ThreadCpuTime.Used - before).Should().BeLessThan(TimeSpan.FromSeconds(0.5));
    }

    /// <summary>A few kilobytes, whose lookup calls another that ignores some glyphs: its work is the square of the text. Each of these took from five seconds to minutes in one call.</summary>
    [Theory]
    [InlineData(0, 800, 1, 4096, false)]
    [InlineData(0, 8000, 1, 4096, false)]
    [InlineData(0, 15_500, 1, 4096, false)]
    [InlineData(0, 15_500, 4, 4096, true)]
    [InlineData(0, 60_000, 1, 4096, true)]
    [InlineData(4, 10, 1, 4096, true)]
    [InlineData(4, 900, 1, 4096, true)]
    [InlineData(13, 900, 1, 1, true)]
    public void A_font_that_has_the_shaper_walk_over_the_text_for_each_letter_is_shaped_in_time(int doublings, int subtables, int calls, int letters, bool isSetAside)
    {
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(LayoutTables.Walking(Font, Letter, doublings, subtables, calls))));
        var before = AdCodicem.Pdf.Tests.ThreadCpuTime.Used;

        bench.Shape(false, (new string('a', letters), Style, "")).Sum(static run => run.Length).Should().Be(letters);

        (AdCodicem.Pdf.Tests.ThreadCpuTime.Used - before).Should().BeLessThan(TimeSpan.FromSeconds(3));
        bench.Shaper.OverLimit.Should().HaveCount(isSetAside ? 1 : 0);
    }

    /// <summary>No table puts a glyph in the text, and HarfBuzz does: four for a letter with its marks, and a walk sixteen times as long. Four seconds in one call.</summary>
    [Fact]
    public void A_font_that_walks_over_letters_written_as_four_is_shaped_in_time()
    {
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(LayoutTables.Walking(LayoutTables.Decomposing(Font, Letter), Letter, 0, 14_800, 3))));
        var before = AdCodicem.Pdf.Tests.ThreadCpuTime.Used;

        bench.Shape(false, (new string('\u1F82', 128), Style, ""));

        (AdCodicem.Pdf.Tests.ThreadCpuTime.Used - before).Should().BeLessThan(TimeSpan.FromSeconds(1));
        bench.Shaper.OverLimit.Should().HaveCount(1);
    }

    /// <summary>A walk takes longer where each glyph is looked for in a set of marks: seven seconds for 128 letters.</summary>
    [Theory]
    [InlineData(1000, false)]
    [InlineData(14_800, true)]
    public void A_font_that_walks_over_marks_out_of_a_set_is_shaped_in_time(int subtables, bool isSetAside)
    {
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(LayoutTables.Walking(Font, Letter, 0, subtables, 3, isOfSet: true))));
        var before = AdCodicem.Pdf.Tests.ThreadCpuTime.Used;

        bench.Shape(false, (new string('a', 128), Style, ""));

        (AdCodicem.Pdf.Tests.ThreadCpuTime.Used - before).Should().BeLessThan(TimeSpan.FromSeconds(1));
        bench.Shaper.OverLimit.Should().HaveCount(isSetAside ? 1 : 0);
    }

    /// <summary>Two kilobytes, and characters that show nothing, which every lookup looks past whatever its flag: each of these took half a minute in one call.</summary>
    [Theory]
    [InlineData("ligature", '\u00AD')]
    [InlineData("context", '\u00AD')]
    [InlineData("chain", '\u00AD')]
    [InlineData("chain", '\u200D')]
    [InlineData("chain", '\u034F')]
    [InlineData("chain from the end", '\u00AD')]
    [InlineData("pair", '\u00AD')]
    [InlineData("cursive", '\u00AD')]
    [InlineData("mark", '\u00AD')]
    public void A_font_that_has_the_shaper_look_past_characters_that_show_nothing_is_shaped_in_time(string kind, char nothing)
    {
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(LayoutTables.Looking(Font, kind, GlyphOf(nothing), GlyphOf('b'), subtables: 1000))));
        var before = AdCodicem.Pdf.Tests.ThreadCpuTime.Used;

        // What is looked for is in the text, or HarfBuzz would pass over the lookup.
        bench.Shape(false, ($"b{new string(nothing, 4000)}b", Style, "")).Should().HaveCountGreaterThan(10);

        (AdCodicem.Pdf.Tests.ThreadCpuTime.Used - before).Should().BeLessThan(TimeSpan.FromSeconds(3));
        bench.Shaper.OverLimit.Should().BeEmpty();
    }

    /// <summary>The letter is a mark, which the lookup ignores: what starts from a character that shows nothing goes past both.</summary>
    [Fact]
    public void A_font_that_has_the_shaper_look_past_letters_it_ignores_too_is_shaped_in_time()
    {
        var font = LayoutTables.With(LayoutTables.Looking(Font, "chain", GlyphOf('\u00AD'), GlyphOf('b'), subtables: 4000, flag: 8), "GDEF", LayoutTables.Write(1, 0, 12, 0, 0, 0, 2, 1, Letter, Letter, 3));
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(font)));
        var before = AdCodicem.Pdf.Tests.ThreadCpuTime.Used;

        bench.Shape(false, ($"b{string.Concat(Enumerable.Repeat("\u00ADa", 2000))}", Style, "")).Should().HaveCountGreaterThan(10);

        (AdCodicem.Pdf.Tests.ThreadCpuTime.Used - before).Should().BeLessThan(TimeSpan.FromSeconds(3));
    }

    /// <summary>The font asks for as much as most, and the text is an ordinary one: a soft hyphen here and there does not have it cut.</summary>
    [Fact]
    public void A_few_characters_that_show_nothing_do_not_have_a_text_cut()
    {
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(LayoutTables.Looking(Font, "chain", GlyphOf('\u00AD'), GlyphOf('b'), subtables: 300))));

        bench.Shape(false, (string.Concat(Enumerable.Repeat("inter\u00ADnational text ", 40)), Style, "")).Should().ContainSingle();
    }

    /// <summary>The glyphs put in the place of a character that shows nothing are passed over as it is, where the script has its features one after the other: each of these took from fifteen seconds to a minute in one call.</summary>
    [Theory]
    [InlineData("", 1, 16_000, 30)]
    [InlineData("", 256, 60, 60)]
    [InlineData("", 1000, 60, 4)]
    [InlineData("\u202E", 256, 60, 60)]
    public void A_font_that_makes_thousands_of_glyphs_of_a_character_that_shows_nothing_is_stopped(string direction, int count, int times, int subtables)
    {
        var table = LayoutTables.Swarming(GlyphOf('\u00AD'), times, Letter, GlyphOf('b'), subtables);
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(LayoutTables.With(LayoutTables.With(Font, "GPOS", new byte[10]), "GSUB", table))));
        var before = AdCodicem.Pdf.Tests.ThreadCpuTime.Used;

        bench.Shape(false, ($"{direction}\uA9A4{new string('\u00AD', count)}", Style, ""));

        (AdCodicem.Pdf.Tests.ThreadCpuTime.Used - before).Should().BeLessThan(TimeSpan.FromSeconds(1));
        bench.Shaper.OverLimit.Should().HaveCount(1);
    }

    /// <summary>A capital is three characters at most: a text short enough may not be once they are written.</summary>
    [Fact]
    public void A_font_that_walks_over_the_text_is_not_given_three_times_as_much_in_capitals()
    {
        var iota = GlyphOf('\u0399');
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(LayoutTables.Walking(Font, iota, 0, 15_000))));

        bench.Shape(false, (new string('\u0399', 128), Style, ""));
        bench.Shaper.OverLimit.Should().BeEmpty();

        bench.Shape(false, (new string('\u0390', 128), $"{Style}; font-variant-caps: small-caps", ""));
        bench.Shaper.OverLimit.Should().HaveCount(1);
    }

    /// <summary>Lookups that do nothing, each used by eighteen features: to go through the text for each took two seconds, and to count the glyphs each time half a minute.</summary>
    [Theory]
    [InlineData(8192, 1, false)]
    [InlineData(8193, 1, true)]
    [InlineData(8000, 2, true)]
    public void A_font_of_lookups_by_the_thousand_is_shaped_without_its_tables(int lookups, int features, bool isSetAside)
    {
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(LayoutTables.With(Font, "GSUB", LayoutTables.Empty(lookups, features)))));
        var before = AdCodicem.Pdf.Tests.ThreadCpuTime.Used;

        bench.Shape(false, (new string('a', 2000), Style, ""));

        (AdCodicem.Pdf.Tests.ThreadCpuTime.Used - before).Should().BeLessThan(TimeSpan.FromSeconds(1));
        bench.Shaper.OverLimit.Should().HaveCount(isSetAside ? 1 : 0);
    }

    /// <summary>HarfBuzz goes through the text for each, after the letters were put in it.</summary>
    [Theory]
    [InlineData(false, 64, false)]
    [InlineData(false, 65, true)]
    [InlineData(false, 8000, true)]
    [InlineData(true, 64, false)]
    [InlineData(true, 65, true)]
    public void A_font_of_more_tables_of_kerning_than_any_has_is_shaped_without_them(bool isOfApple, int tables, bool isSetAside)
    {
        int[] kerning = [.. isOfApple ? (int[])[0, 22, 0, 0] : [0, 20, 1], 1, 6, 0, 0, Letter, GlyphOf('b'), -50];
        int[] header = isOfApple ? [1, 0, 0, tables] : [0, tables];
        var font = Encoding.Latin1.GetString(LayoutTables.With(LayoutTables.With(Font, "GPOS", new byte[10]), "GSUB", LayoutTables.Substitution(GlyphOf('x'), [.. Enumerable.Repeat(Letter, 15)])));
        var kerned = LayoutTables.With(Encoding.Latin1.GetBytes(font.Replace("gasp", "kern", StringComparison.Ordinal)), "kern", LayoutTables.Write([.. header, .. Enumerable.Repeat(kerning, tables).SelectMany(static table => table)]));
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(kerned)));
        var before = AdCodicem.Pdf.Tests.ThreadCpuTime.Used;

        bench.Shape(false, (new string('x', 4000), Style, ""));
        bench.Shape(false, ("ab", Style, ""))[0].Shaped.Advance.Should().Be(ShapingBench.Shape("ab", $"{Style}; font-kerning: none")[0].Shaped.Advance - (isSetAside ? 0 : 50 * tables));

        (AdCodicem.Pdf.Tests.ThreadCpuTime.Used - before).Should().BeLessThan(TimeSpan.FromSeconds(1));
        bench.Shaper.OverLimit.Should().HaveCount(isSetAside ? 1 : 0);
    }

    /// <summary>A thousand tables of kerning are more than any font has, which a caller may allow.</summary>
    [Theory]
    [InlineData(1, true)]
    [InlineData(2000, true)]
    [InlineData(40_000, false)]
    [InlineData(int.MaxValue, false)]
    public void A_font_may_ask_for_more_where_the_caller_says_so(int limit, bool isSetAside)
    {
        int[] kerning = [0, 20, 1, 1, 6, 0, 0, Letter, GlyphOf('b'), -1];
        var font = Encoding.Latin1.GetString(LayoutTables.With(LayoutTables.With(Font, "GPOS", new byte[10]), "GSUB", new byte[10]));
        var kerned = LayoutTables.With(Encoding.Latin1.GetBytes(font.Replace("gasp", "kern", StringComparison.Ordinal)), "kern", LayoutTables.Write([0, 1000, .. Enumerable.Repeat(kerning, 1000).SelectMany(static table => table)]));
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(kerned)), limit: new ShapingLimit(limit));

        bench.Shape(false, ("ab", Style, ""))[0].Shaped.Advance.Should().Be(ShapingBench.Shape("ab", $"{Style}; font-kerning: none")[0].Shaped.Advance - (isSetAside ? 0 : 1000));

        bench.Shaper.OverLimit.Should().HaveCount(isSetAside ? 1 : 0);
    }

    /// <summary>What is counted is more than the glyphs compared: each subtable, and each thing HarfBuzz says, by itself and for the length of the text.</summary>
    [Theory]
    [InlineData(30, 0, 1, true)]
    [InlineData(54, 0, 1000, true)]
    [InlineData(40, 0, 1000, false)]
    [InlineData(0, 60, 1000, true)]
    [InlineData(0, 40, 1000, false)]
    public void Where_little_is_allowed_all_that_is_done_counts(int lookups, int tables, int length, bool isSetAside)
    {
        int[] kerning = [0, 20, 1, 1, 6, 0, 0, Letter, GlyphOf('b'), -1];
        var empty = LayoutTables.With(LayoutTables.With(Font, "GPOS", new byte[10]), "GSUB", lookups == 0 ? new byte[10] : LayoutTables.Lookups(false, new int[lookups], [1, 0, 1, 8, 1, 6, 0, 1, 1, Letter]));
        var font = LayoutTables.With(Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(empty).Replace("gasp", "kern", StringComparison.Ordinal)), "kern", LayoutTables.Write([0, tables, .. Enumerable.Repeat(kerning, tables).SelectMany(static table => table)]));
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(font)), limit: new ShapingLimit(1));

        bench.Shape(false, (new string('a', length), Style, ""));

        bench.Shaper.OverLimit.Should().HaveCount(isSetAside ? 1 : 0);
    }

    /// <summary>HarfBuzz reads version 1.2, which OpenType does not have, by offsets of thirty-two bits after those of 1.1: ten seconds, for a table that says it has no lookup.</summary>
    [Theory]
    [InlineData(2000, 0)]
    [InlineData(int.MaxValue, 1)]
    public void A_table_of_a_version_to_come_is_used_where_nothing_is_counted_alone(int limit, int drawn)
    {
        int[] lists = [1, 0x4446, 0x4C54, 8, 4, 0, 0, 0xFFFF, 1, 0, 1, 0x6363, 0x6D70, 8, 0, 1, 0]; // DFLT, whose one feature is ccmp, of one lookup.
        var table = LayoutTables.Write([1, 2, 0, 0, 0, 0, 0, 0, 26, 0, 46, 0, 60, .. lists, 1, 0, 6, 1, 0, 1, 8, 1, 6, 1, 1, 1, Letter]);
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(LayoutTables.With(LayoutTables.With(Font, "GPOS", new byte[10]), "GSUB", table))), limit: new ShapingLimit(limit));

        ShapingBench.Ids(bench.Shape(false, ("a", Style, ""))[0]).Should().Equal(Letter + drawn);

        bench.Shaper.OverLimit.Should().HaveCount(1 - drawn);
    }

    /// <summary>A text past its limit is left there: eight thousand lookups are still announced, for each of which its characters that show nothing would be looked for.</summary>
    [Fact]
    public void A_text_past_its_limit_costs_no_more()
    {
        int[] doubling = [2, 0, 1, 8, 1, 8, 1, 14, 1, 1, Letter, 2, Letter, Letter];
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(LayoutTables.With(LayoutTables.With(Font, "GPOS", new byte[10]), "GSUB", LayoutTables.Lookups(false, [.. Enumerable.Repeat(0, 6), .. Enumerable.Repeat(1, 8000)], doubling, [1, 0, 0])))));
        var before = AdCodicem.Pdf.Tests.ThreadCpuTime.Used;

        bench.Shape(false, (new string('a', 4095) + "\u200B", Style, ""));

        (AdCodicem.Pdf.Tests.ThreadCpuTime.Used - before).Should().BeLessThan(TimeSpan.FromSeconds(1));
        bench.Shaper.OverLimit.Should().HaveCount(1);
    }

    /// <summary>One letter is within the limit, and a few words are not: the font is as it is for both.</summary>
    [Fact]
    public void A_font_too_heavy_for_some_words_is_set_aside_for_a_letter_too()
    {
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(LayoutTables.Walking(Font, Letter, 0, 5000))), limit: new ShapingLimit(200));

        bench.Shape(false, ("a", Style, ""));

        bench.Shaper.OverLimit.Should().HaveCount(1);
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public void A_font_that_compares_more_than_any_is_set_aside(int lookups, bool isSetAside)
    {
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(LayoutTables.With(Font, "GSUB", LayoutTables.Lookups(false, new int[lookups], [5, 0, 1, 8, 3, 65535, 0])))));

        bench.Shape(false, ("a", Style, ""));

        bench.Shaper.OverLimit.Should().HaveCount(isSetAside ? 1 : 0);
    }

    /// <summary>What has a text cut is in the tables, which are not used.</summary>
    [Fact]
    public void A_font_set_aside_is_given_a_text_whole()
    {
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(LayoutTables.With(Font, "GSUB", LayoutTables.Lookups(false, new int[3], [5, 0, 1, 8, 3, 65535, 0])))));

        bench.Shape(false, ("a" + new string('\u00AD', 200), Style, "")).Should().ContainSingle();
    }

    /// <summary>A character that shows nothing becomes sixty-four, which every rule looks past.</summary>
    [Theory]
    [InlineData("\u00AD", true)]
    [InlineData("x", false)]
    public void What_comes_of_characters_that_show_nothing_counts_as_they_do(string character, bool isSetAside)
    {
        int[] adding = [2, 0, 1, 8, 1, 8, 1, 14, 1, 1, GlyphOf(character[0]), 64, .. Enumerable.Repeat(Letter, 64)];
        int[] looking = [5, 0, 1, 8, 1, 8, 1, 14, 1, 1, Letter, 1000, .. Enumerable.Repeat(2002, 1000), 2, 0, GlyphOf('b')];
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(LayoutTables.With(LayoutTables.With(Font, "GPOS", new byte[10]), "GSUB", LayoutTables.Lookups(false, [0, 1], adding, looking)))));

        bench.Shape(false, (string.Concat(Enumerable.Repeat(character, 10)) + new string('c', 40), Style, ""));

        bench.Shaper.OverLimit.Should().HaveCount(isSetAside ? 1 : 0);
    }

    /// <summary>Sixteen glyphs a character and sixty-four more are allowed.</summary>
    [Theory]
    [InlineData(4, 32, false)]
    [InlineData(5, 29, true)]
    public void A_text_has_no_more_glyphs_than_any_writing_needs(int length, int times, bool isSetAside)
    {
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(LayoutTables.With(Font, "GSUB", LayoutTables.Substitution(Letter, [.. Enumerable.Repeat(Letter, times)])))));

        bench.Shape(false, (new string('a', length), Style, "")).Sum(static run => run.Shaped.Run.Glyphs.Length).Should().Be(isSetAside ? length : length * times);

        bench.Shaper.OverLimit.Should().HaveCount(isSetAside ? 1 : 0);
    }

    /// <summary>Each of forty lookups moves the letter by as much as it can.</summary>
    [Fact]
    public void A_glyph_goes_no_farther_than_sixty_times_its_size()
    {
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(LayoutTables.With(Font, "GPOS", LayoutTables.Lookups(true, new int[40], [1, 0, 1, 8, 1, 12, 7, 32767, 32767, 32767, 1, 1, Letter])))));

        var glyph = bench.Shape(false, ("a", Style, ""))[0].Shaped.Run.Glyphs[0];

        (glyph.Advance, glyph.OffsetX, glyph.OffsetY).Should().Be((1 << 20, 1 << 20, 1 << 20));
    }

    /// <summary>The glyphs are numbered from zero: that of their count is none.</summary>
    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public void A_glyph_past_the_last_is_the_one_of_what_is_missing(int past)
    {
        var fonts = new PdfFontRegistry(builder => builder.AddFont(Font));
        var number = fonts.Faces[0].GlyphCount + past;
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(LayoutTables.With(Font, "GSUB", LayoutTables.Substitution(Letter, number)))));

        ShapingBench.Ids(bench.Shape(false, ("a", Style, ""))[0]).Should().Equal(past < 0 ? number : 0);
    }

    /// <summary>A text is cut where the font asks for much, and where nothing is counted, no font does.</summary>
    [Theory]
    [InlineData(2000, false)]
    [InlineData(int.MaxValue, true)]
    public void A_heavy_font_is_given_a_text_whole_where_nothing_is_counted(int limit, bool isWhole)
    {
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(LayoutTables.With(Font, "GPOS", LayoutTables.Pairs(4000)))), limit: new ShapingLimit(limit));

        (bench.Shape(false, (new string('a', 4096), Style, "")).Count == 1).Should().Be(isWhole);
    }

    /// <summary>Three kilobytes, of which HarfBuzz tries a lookup on each consonant as it puts the letters of a syllable in order: half a minute, and a second for a letter alone.</summary>
    [Theory]
    [InlineData(63, 1300, 4096, true)]
    [InlineData(63, 10_800, 1, true)]
    [InlineData(2, 10, 300, false)]
    public void A_font_that_has_the_shaper_try_lookups_on_each_consonant_is_shaped_in_time(int times, int subtables, int length, bool isSetAside)
    {
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(LayoutTables.Reordering(Font, Letter, GlyphOf('b'), times, subtables))));
        var before = AdCodicem.Pdf.Tests.ThreadCpuTime.Used;

        var glyphs = bench.Shape(false, (new string('\u0915', length), Style, "")).Sum(static run => run.Shaped.Run.Glyphs.Length);

        (AdCodicem.Pdf.Tests.ThreadCpuTime.Used - before).Should().BeLessThan(TimeSpan.FromSeconds(1));
        glyphs.Should().Be(isSetAside ? length : times * length);
        bench.Shaper.OverLimit.Should().HaveCount(isSetAside ? 1 : 0);
    }

    /// <summary>Each subtable takes three searches, for which a glyph compared was counted: ten seconds for 73 KB.</summary>
    [Theory]
    [InlineData(15_500, 4, false)]
    [InlineData(500, 64, true)]
    public void A_font_of_subtables_by_the_thousand_is_shaped_in_time(int subtables, int times, bool isSetAside)
    {
        var font = LayoutTables.With(LayoutTables.With(Font, "GPOS", LayoutTables.Pairs(subtables)), "GSUB", LayoutTables.Substitution(Letter, [.. Enumerable.Repeat(Letter, times)]));
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(font)));
        var before = AdCodicem.Pdf.Tests.ThreadCpuTime.Used;

        bench.Shape(false, (new string('a', 4096), Style, ""));

        (AdCodicem.Pdf.Tests.ThreadCpuTime.Used - before).Should().BeLessThan(TimeSpan.FromSeconds(3));
        bench.Shaper.OverLimit.Should().HaveCount(isSetAside ? 1 : 0);
    }

    /// <summary>HarfBuzz goes through the sets of marks when it is given the face: more than a second for 16 MB, and again each time the face is opened.</summary>
    [Theory]
    [InlineData(1, 100, 0, false)]
    [InlineData(100, 100, 0, true)]
    [InlineData(100, 100, 10_000, false)]
    public void A_font_whose_sets_of_marks_are_read_over_and_over_is_shaped_without_its_tables(int sets, int ranges, int padding, bool isSetAside)
    {
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(LayoutTables.With(Font, "GDEF", LayoutTables.MarkSets(sets, ranges, padding)))));

        bench.Shape(false, ("a", Style, ""));

        bench.Shaper.OverLimit.Should().HaveCount(isSetAside ? 1 : 0);
    }

    /// <summary>A character that shows nothing may ask for more than a text is cut at, where the caller allows it: it is a text of its own then, and the next follows.</summary>
    [Fact]
    public void A_character_that_asks_for_much_alone_is_shaped_alone()
    {
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(LayoutTables.With(Font, "GSUB", LayoutTables.Context(Letter, 240, 30_000, 0)))), limit: new ShapingLimit(600_000));
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var runs = new List<TextRun>();

        bench.Shape("x\u00ADx", Style, runs, stop.Token);

        runs.Sum(static run => run.Length).Should().Be(3);
    }

    /// <summary>A mark is placed by its box where no table says, and the box of this one takes sixty thousand operators to find. Found again for each, four thousand took a minute.</summary>
    [Fact]
    public void A_font_whose_boxes_take_long_to_find_has_each_found_once()
    {
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(Heavy("a\u0301"))));
        var before = AdCodicem.Pdf.Tests.ThreadCpuTime.Used;

        var run = bench.Shape(false, ($"a{new string('\u0301', 4000)}", "font-family: Heavy", ""))[0];

        (AdCodicem.Pdf.Tests.ThreadCpuTime.Used - before).Should().BeLessThan(TimeSpan.FromSeconds(1));
        run.Shaped.Run.Glyphs[^1].OffsetY.Should().NotBe(0);
        bench.Shaper.OverLimit.Should().BeEmpty();
    }

    /// <summary>The same marks are placed the same, whether their boxes were found for texts before or are for this one.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_font_of_many_boxes_that_take_long_to_find_places_the_first_marks_alone(bool isFirst)
    {
        var marks = string.Concat(Enumerable.Range(0, 30).Select(static mark => (char)('\u0300' + mark)));
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(Heavy($"a{marks}"))), new ShapeCache(0));
        var before = AdCodicem.Pdf.Tests.ThreadCpuTime.Used;

        if (!isFirst)
        {
            foreach (var mark in marks)
            {
                bench.Shape(false, ($"a{mark}", "font-family: Heavy", ""))[0].Shaped.Run.Glyphs[^1].OffsetY.Should().NotBe(0);
            }

            bench.Shaper.OverLimit.Should().BeEmpty();
        }

        bench.Shape(false, ($"a{marks}", "font-family: Heavy", ""))[0].Shaped.Run.Glyphs.ToArray().Count(static glyph => glyph.OffsetY != 0).Should().BeInRange(1, 20);

        bench.Shaper.OverLimit.Should().HaveCount(1);
        (AdCodicem.Pdf.Tests.ThreadCpuTime.Used - before).Should().BeLessThan(TimeSpan.FromSeconds(3));
    }

    /// <summary>One table draws a letter the text has not by many glyphs, the other kerns: neither walks over what the other adds.</summary>
    [Fact]
    public void A_font_that_draws_a_rare_letter_by_many_glyphs_keeps_its_kerning()
    {
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(LayoutTables.With(Font, "GSUB", LayoutTables.Substitution(GlyphOf('z'), [.. Enumerable.Repeat(Letter, 18)])))));

        bench.Shape(false, (string.Concat(Enumerable.Repeat("AVATAR To ", 400)), Style, "")).Should().NotBeEmpty();

        bench.Shaper.OverLimit.Should().BeEmpty();
    }

    [Fact]
    public void A_document_is_stopped_between_two_runs()
    {
        using var bench = new ShapingBench();
        using var stop = new CancellationTokenSource();
        stop.Cancel();

        FluentActions.Invoking(() => bench.Shaper.Shape("a".AsMemory(), [0], [new TextPart(1, new Style.StyleBench().Resolve(Style), "")], [], stop.Token)).Should().Throw<OperationCanceledException>();
    }

    [Fact]
    public void A_glyph_the_font_does_not_have_is_its_box() => ShapingBench.Ids(Shape(LayoutTables.Substitution(Letter, 65_000, Letter), "a")).Should().Equal(0, Letter);

    [Fact]
    public void Tables_changed_at_random_give_the_glyphs_of_the_text_or_less()
    {
        const string Text = "AVATAR office 1/2 e\u0301 \u0416\u0443\u043A";
        var random = new Random(20_270_101);
        string[] tags = ["GDEF", "GPOS", "GSUB"];

        for (var round = 0; round < 300; round++)
        {
            var font = Font.ToArray();
            var (offset, length) = LayoutTables.Find(font, tags[round % 3]);

            // Near the start are the offsets everything hangs from.
            var reach = round % 2 == 0 ? Math.Min(length, 400) : length;

            for (var change = 0; change < 1 + (round % 40); change++)
            {
                font[offset + random.Next(reach)] = (byte)random.Next(256);
            }

            using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(font)));

            foreach (var run in bench.Shape(false, (Text, $"{Style}; font-variant-numeric: diagonal-fractions", "")))
            {
                var (glyphs, face) = (run.Shaped.Run.Glyphs.ToArray(), run.Shaped.Run.Face);
                glyphs.Length.Should().BeLessThanOrEqualTo(ShapedFace.MostGlyphsOfAny + (ShapedFace.MostGlyphsOfCharacter * run.Length));
                glyphs.Should().OnlyContain(glyph => glyph.Id >= 0 && glyph.Id < face.GlyphCount && glyph.Cluster >= 0 && glyph.Cluster < run.Length);
            }
        }
    }

    [Fact]
    public void A_distance_past_any_page_is_cut()
    {
        using var bench = new ShapingBench();

        bench.Shape(false, (" ", $"{Style}; font-size: 0.001px; word-spacing: 100000000px", ""))[0].Shaped.Advance.Should().Be(1 << 20);
        bench.Shape(false, (" ", $"{Style}; font-size: 0; word-spacing: 1px", ""))[0].Width.Should().Be(0);
    }

    /// <summary>One that kept its tables would have said how far over the letter the accent goes.</summary>
    [Fact]
    public void A_mark_goes_over_its_letter_by_their_boxes_where_the_font_does_not_say()
    {
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(LayoutTables.With(LayoutTables.With(Font, "GPOS", new byte[10]), "GDEF", new byte[12]))));

        var glyphs = bench.Shape(false, ("h\u0301x\u0301", Style, ""))[0].Shaped.Run.Glyphs.ToArray();

        glyphs.Should().HaveCount(4);
        (glyphs[1].Advance, glyphs[3].Advance).Should().Be((0, 0));
        glyphs[1].OffsetY.Should().BeGreaterThan(glyphs[3].OffsetY, "an h is higher than an x");

        // A space has no box.
        bench.Shape(false, ("\u00A0\u0301", Style, "")).Sum(static run => run.Shaped.Run.Glyphs.Length).Should().Be(2);
    }

    [Fact]
    public void A_text_that_shows_nothing_may_be_drawn_by_nothing()
    {
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(LayoutTables.With(Font, "GSUB", LayoutTables.Substitution(GlyphOf('\u200B'))))));

        bench.Shape(false, ("\u200B\u200B", Style, ""))[0].Shaped.Run.Glyphs.Length.Should().Be(0);
        bench.Shaper.OverLimit.Should().BeEmpty();
    }

    /// <summary>The tables of layout at the end of the file are cut, and it opens still: they are read when the face is, and again when HarfBuzz asks for them.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_font_whose_tables_of_layout_alone_are_cut_says_so_each_time(bool isMeasured)
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        var (offset, length) = LayoutTables.Find(Font, "GSUB");
        var whole = LayoutTables.With(Font, "GSUB", Font.AsSpan(offset, length).ToArray());
        File.WriteAllBytes(path, whole);

        try
        {
            var fonts = new PdfFontRegistry(builder => builder.AddFont(path));
            var source = (AdCodicem.Pdf.Fonts.Embedding.IFontProgramSource)fonts;
            using var buffer = new HarfBuzzSharp.Buffer();
            using var face = isMeasured ? new ShapedFace(fonts.Faces[0], source.Open(fonts.Faces[0]), ShapingLimit.Default) : null;
            using var bench = new ShapingBench(fonts);

            var isWhole = !TryCut(path, whole.Length - 100, isUsed: isMeasured);

            var shape = () =>
            {
                if (face is null)
                {
                    bench.Shape(false, ("office", Style, ""));
                }
                else
                {
                    face.Shape(buffer, new ShapeQuery("office", 0, 6) { Settings = new ShapeSettings(fonts.Faces[0], FontFeatures.None, 1, "", false) });
                }
            };

            if (isWhole)
            {
                shape.Should().NotThrow();

                return;
            }

            shape.Should().Throw<PdfFontFormatException>();
            shape.Should().Throw<PdfFontFormatException>("the table was not taken for one the font lacks");

            using (var file = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
            {
                file.Write(whole);
            }

            shape.Should().NotThrow("what went wrong is forgotten once it is said");
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>A file held open cannot be had for oneself.</summary>
    [Fact]
    public void The_file_of_a_font_is_let_go_of_once_the_font_is_not_used()
    {
        var directory = Directory.CreateTempSubdirectory();

        try
        {
            string[] paths = [.. Enumerable.Range(0, TextShaper.MostFaces + 1).Select(i => Path.Combine(directory.FullName, $"{i}.ttf"))];

            foreach (var path in paths)
            {
                File.WriteAllBytes(path, Font);
            }

            var fonts = new PdfFontRegistry(builder =>
            {
                for (var i = 0; i < paths.Length; i++)
                {
                    var name = (PdfFontFamily)$"F{i}";
                    builder.AddFont(paths[i], options => options.KnownAs(name));
                }
            });

            using (var bench = new ShapingBench(fonts))
            {
                bench.Shape(false, [.. paths.Select(static (_, i) => ("a", $"font-family: F{i}", ""))]);

                IsHeld(paths[0]).Should().BeFalse("it was asked for before the others");
                IsHeld(paths[^1]).Should().BeTrue();
            }

            IsHeld(paths[^1]).Should().BeFalse();

            var opened = ((AdCodicem.Pdf.Fonts.Embedding.IFontProgramSource)fonts).Open(fonts.Faces[0]);

            if (TryCut(paths[0], 2000, isUsed: true))
            {
                opened.Invoking(program => ShapedFace.Of(fonts.Faces[0], program, ShapingLimit.Default)).Should().Throw<PdfFontFormatException>();
            }
            else
            {
                ShapedFace.Of(fonts.Faces[0], opened, ShapingLimit.Default).Dispose();
            }

            IsHeld(paths[0]).Should().BeFalse();
        }
        finally
        {
            directory.Delete(recursive: true);
        }

        static bool IsHeld(string path)
        {
            try
            {
                using var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

                return false;
            }
            catch (IOException)
            {
                return true;
            }
        }
    }

    [Fact]
    public void A_font_whose_file_is_cut_while_it_is_used_says_so_and_harms_nothing_else()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        File.WriteAllBytes(path, Font);

        try
        {
            var fonts = new PdfFontRegistry(builder => builder.AddFont(path));
            using var bench = new ShapingBench(fonts);
            bench.Shape(false, ("a", "font-family: 'Noto Sans'; font-kerning: none", ""));

            var isCut = TryCut(path, 2000, isUsed: true);
            using var late = new ShapingBench(fonts);
            var shape = () => late.Shape(false, ("office", Style, ""));

            if (!isCut)
            {
                shape.Should().NotThrow();

                return;
            }

            shape.Should().Throw<PdfFontFormatException>();
            shape.Should().Throw<PdfFontFormatException>("the table was not taken for one the font lacks");
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Cuts the file of a font: Windows refuses it for one that is open to be read, which stays whole.</summary>
    private static bool TryCut(string path, int length, bool isUsed)
    {
        var cut = () =>
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
            file.SetLength(length);
        };

        if (isUsed && OperatingSystem.IsWindows())
        {
            cut.Should().Throw<IOException>();

            return false;
        }

        cut();

        return true;
    }

    [Fact]
    public void Native_memory_is_given_back()
    {
        // The tables of layout of the font alone are some hundred kilobytes, copied for each shaper: 300 MB at least, were they kept.
        Shapers(1000);
        var before = Resident();
        Shapers(3000);

        (Resident() - before).Should().BeLessThan(100L << 20);

        static void Shapers(int count)
        {
            for (var i = 0; i < count; i++)
            {
                using var bench = new ShapingBench();
                bench.Shape(false, ("AV", Style, ""));
            }
        }

        static long Resident()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            using var process = Process.GetCurrentProcess();

            // What the collector keeps for later is not native memory lost.
            return process.WorkingSet64 - GC.GetGCMemoryInfo().TotalCommittedBytes;
        }
    }

    /// <summary>A font without tables of layout, each of whose glyphs is drawn by some sixty thousand operators.</summary>
    private static byte[] Heavy(string characters)
    {
        var curve = string.Join(' ', Enumerable.Range(0, 48).Select(static i => i % 2 == 0 ? "3" : "-2")) + " rrcurveto ";
        var leaf = CffFile.Code(string.Concat(Enumerable.Repeat(curve, 250)) + "return");
        var glyph = CffFile.Code("0 0 rmoveto " + string.Concat(Enumerable.Repeat("-107 callsubr ", 250)) + "endchar");
        byte[][] glyphs = [CffFile.Code("endchar"), .. Enumerable.Repeat(glyph, FontFile.GlyphCount - 1)];

        return FaceFile.Of("Heavy", characters).Without("glyf").Without("loca")
            .With("CFF ", new CffFile { Glyphs = [.. glyphs], Local = [[leaf]], OffsetSize = 3, Set = [2, .. FontFile.Words(1, FontFile.GlyphCount - 2)] }.ToArray()).ToArray();
    }

    private static int GlyphOf(char character)
    {
        using var opened = ((AdCodicem.Pdf.Fonts.Embedding.IFontProgramSource)ShapingBench.Fonts).Open(ShapingBench.Shape("a", Style)[0].Shaped.Run.Face);

        return opened.Program.GlyphOf(character);
    }

    private static TextRun Shape(byte[] substitution, string text)
    {
        using var bench = new ShapingBench(new PdfFontRegistry(builder => builder.AddFont(LayoutTables.With(Font, "GSUB", substitution))));

        return bench.Shape(false, (text, Style, "")).Should().ContainSingle().Subject;
    }
}
