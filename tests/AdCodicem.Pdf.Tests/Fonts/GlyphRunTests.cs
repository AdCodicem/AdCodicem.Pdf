using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Fonts.Embedding;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>M08's seventh slice: glyphs already shaped, drawn where their shaper put them.</summary>
public class GlyphRunTests
{
    /// <summary>1,000 units per em: a unit of the face is a thousandth of the size.</summary>
    private static readonly TestFace Noto = new(TestFonts.NotoSans);

    private static readonly PdfTextStyle Ten = PdfTextStyle.CreateBuilder().OfSize(10).Build();

    [Fact]
    public void A_glyph_where_the_font_has_it_is_shown_without_an_adjustment()
    {
        var (lines, _) = Draw(Noto.Run("AB"), Ten);

        lines.Should().ContainInOrder("BT", "72 700 Td", "[(\0\u0001\0\u0002)] TJ", "ET");
    }

    [Fact]
    public void Kerning_and_offsets_move_a_glyph_and_the_next_from_where_it_would_be()
    {
        var (a, b) = (Noto.Glyph('A', 0), Noto.Glyph('B', 1));

        Shown(Noto.Run("AB", a with { Advance = a.Advance - 40 }, b)).Should().Be("[(\0\u0001) 40(\0\u0002)] TJ");
        Shown(Noto.Run("AB", a with { OffsetX = 25 }, b)).Should().Be("[ -25(\0\u0001) 25(\0\u0002)] TJ");
    }

    [Fact]
    public void What_rounding_leaves_is_carried_and_never_adds_up()
    {
        // 501 units of 2,048 are 244.63 thousandths, and the font declares 245: a thousand glyphs end 371 sooner than declared.
        var source = new TestFace(FontFile.Sound().ToArray());
        var run = new PdfGlyphRun(source.Face, new string('A', 1000), [.. Enumerable.Range(0, 1000).Select(i => new PdfGlyph(1, i, 501))]);

        Adjustments(Shown(run, source)).Sum().Should().BeInRange(370, 372);
    }

    [Fact]
    public void A_glyph_above_the_baseline_is_raised_and_the_next_is_not()
    {
        var (a, b) = (Noto.Glyph('A', 0), Noto.Glyph('B', 1));

        var (lines, _) = Draw(Noto.Run("AB", a with { OffsetY = 120 }, b), Ten);

        lines.Should().ContainInOrder("1.2 Ts", "[(\0\u0001)] TJ", "0 Ts", "[(\0\u0002)] TJ");
    }

    [Fact]
    public void Glyphs_that_draw_a_cluster_together_say_its_text()
    {
        var (lines, characters) = Draw(Noto.Run("xe\u0301y", Noto.Glyph('x', 0), Noto.Glyph('e', 1), Noto.Glyph('´', 1) with { Advance = 0 }, Noto.Glyph('y', 3)), Ten);

        lines.Should().ContainInOrder("[(\0\u0001)] TJ", "EMC");
        lines.Count(line => line.EndsWith("BDC", StringComparison.Ordinal)).Should().Be(1);
        characters.Should().Contain(["<0001> <0078>", "<0002> <00650301>", "<0003> <FFFD>", "<0004> <0079>"]);
    }

    [Theory]
    [InlineData(false, "<0001> <006600660069>", "<0002> <0078>")]
    [InlineData(true, "<0001> <0078>", "<0002> <006600660069>")]
    public void A_glyph_that_draws_several_characters_maps_to_them_in_either_direction(bool leftward, params string[] expected)
    {
        var (ligature, x) = (Noto.Glyph('f', 0), Noto.Glyph('x', 3));

        var (lines, characters) = Draw(leftward ? Noto.Run("ffix", x, ligature) : Noto.Run("ffix", ligature, x), Ten);

        characters.Should().Contain(expected);
        lines.Should().NotContain(line => line.EndsWith("BDC", StringComparison.Ordinal));
    }

    [Fact]
    public void Characters_before_the_first_cluster_are_not_lost() =>
        Draw(Noto.Run("\u200DAB", Noto.Glyph('A', 1), Noto.Glyph('B', 2)), Ten).Characters.Should().Contain("<0001> <200D0041>");

    [Fact]
    public void Spacing_is_added_once_a_cluster_and_the_space_between_words_after_a_space()
    {
        var style = Ten.ToBuilder().SpaceCharactersBy(1).SpaceWordsBy(2).Build();
        var (e, mark) = (Noto.Glyph('e', 0), Noto.Glyph('´', 0));

        // 1 point is 100 thousandths of 10: a viewer adds it after each of two glyphs, of which the run has it after one.
        Shown(Noto.Run("e\u0301x", e, mark, Noto.Glyph('x', 2)), style: style, line: 0).Should().Be("[(\0\u0001) 100(\0\u0002)] TJ");
        Shown(Noto.Run("a b", Noto.Glyph('a', 0), Noto.Glyph(' ', 1), Noto.Glyph('b', 2)), style: style).Should().Be("[(\0\u0001\0\u0002) -200(\0\u0003)] TJ");
    }

    [Theory]
    [InlineData(' ', true)]
    [InlineData('\t', true)]
    [InlineData('\n', true)]
    [InlineData('\u2003', true)]
    [InlineData('\u00A0', false)]
    [InlineData('a', false)]
    public void The_space_between_words_follows_each_white_space_but_the_no_break_one(char character, bool isSpaced)
    {
        var run = Noto.Run($"a{character}b", Noto.Glyph('a', 0), Noto.Glyph(' ', 1), Noto.Glyph('b', 2));

        Shown(run, style: Ten.ToBuilder().SpaceWordsBy(2).Build()).Contains(" -200(", StringComparison.Ordinal).Should().Be(isSpaced);
    }

    [Fact]
    public void A_character_the_face_lacks_is_drawn_by_its_own_box_reported_and_still_extracted()
    {
        var box = new PdfGlyph(0, 1, Noto.Glyph(' ', 0).Advance);
        var run = Noto.Run("A字", Noto.Glyph('A', 0), box);

        var (file, report) = Generate(run, Ten, new PdfGenerationOptions { Compress = false });

        Encoding.Latin1.GetString(file).Should().Contain("<0002> <5B57>");
        report.Diagnostics.Should().ContainSingle().Which.ToString().Should().Contain("U+5B57").And.Contain("NotoSans");
    }

    [Fact]
    public void A_character_the_face_lacks_is_refused_where_the_options_say_so()
    {
        var run = Noto.Run("A字", Noto.Glyph('A', 0), new PdfGlyph(0, 1, 600));
        var options = new PdfGenerationOptions { MissingCharacters = PdfMissingCharacterPolicy.Refuse };

        FluentActions.Invoking(() => Generate(run, Ten, options)).Should().Throw<ArgumentException>().WithMessage("*U+5B57*").WithParameterName("run");
        FluentActions.Invoking(() => Generate(Noto.Run("A"), Ten, options)).Should().NotThrow();
        FluentActions.Invoking(() => Generate(null!, Ten, options)).Should().Throw<ArgumentNullException>().WithParameterName("run");
    }

    [Theory]
    [InlineData("abcd", "U+0061, U+0062", 0, 0, 0, 0, 5, 2)] // Glyph, cluster, and so on.
    [InlineData("abcd", "U+0061, U+0062", 5, 0, 0, 0, 5, 2)]
    [InlineData("abcd", "U+0061, U+0062", 5, 2, 0, 0, 5, 0)]
    [InlineData("abcd", "U+0063, U+0064", 5, 2, 0, 2, 5, 0)]
    [InlineData("abcd", "U+0063, U+0064", 5, 0, 0, 2, 5, 2)]
    [InlineData("abcd", "U+0061, U+0062, U+0063, U+0064", 5, 2, 0, 2)]
    public void What_is_missing_is_the_text_of_the_cluster_once(string text, string expected, params int[] glyphs) =>
        GlyphRunText.MissingOf(new PdfGlyphRun(Noto.Face, text, [.. glyphs.Chunk(2).Select(pair => new PdfGlyph(pair[0], pair[1], 500))]))
            .ToString().Should().Be(expected);

    [Theory]
    [InlineData(256, false)]
    [InlineData(257, true)]
    public void The_page_says_a_text_longer_than_a_font_does(int length, bool isMarked)
    {
        var run = Noto.Run(new string('a', length), Noto.Glyph('A', 0));

        Draw(run, Ten).Lines.Any(line => line.Contains($"/ActualText ({run.Text})", StringComparison.Ordinal)).Should().Be(isMarked);
    }

    [Fact]
    public void A_face_the_document_was_not_given_is_refused()
    {
        var run = new PdfGlyphRun(new TestFace(TestFonts.NotoSans).Face, "A", [new PdfGlyph(1, 0, 1)]);

        FluentActions.Invoking(() => Generate(run, Ten, new PdfGenerationOptions())).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new PdfGenerator().Begin(new MemoryStream()).AddPage(PdfPageSize.A4).DrawGlyphs(run, 0, 0, Ten))
            .Should().Throw<ArgumentException>().WithMessage("*not one of the registry's*");
    }

    [Fact]
    public void A_run_without_a_glyph_draws_nothing()
    {
        var (file, _) = Generate(Noto.Run(""), Ten, new PdfGenerationOptions { Compress = false });

        Encoding.Latin1.GetString(file).Should().NotContain("BT").And.NotContain("/Type0");
    }

    [Theory]
    [InlineData(-1, 0, "*number -1*")]
    [InlineData(100_000, 0, "*number 100000*")]
    [InlineData(4, 0, "*number 4*")]
    [InlineData(1, -1, "*character at -1*")]
    [InlineData(1, 2, "*character at 2*")]
    public void A_glyph_or_a_cluster_there_is_none_of_is_refused(int glyph, int cluster, string message) =>
        FluentActions.Invoking(() => new PdfGlyphRun(new TestFace(FontFile.Font(true, [], [], [], []).ToArray()).Face, "ab", [new PdfGlyph(glyph, cluster, 0)])).Should().Throw<ArgumentException>().WithMessage(message);

    [Theory]
    [InlineData(0, 2, 1)]
    [InlineData(1, 0, 2)]
    public void Clusters_that_go_both_ways_are_refused(params int[] clusters) =>
        FluentActions.Invoking(() => RunOf(clusters)).Should().Throw<ArgumentException>().WithMessage("*both ways*");

    [Theory]
    [InlineData(1, 1, 0)]
    [InlineData(0, 0, 1)]
    public void Clusters_that_repeat_go_the_way_of_the_others(params int[] clusters) => RunOf(clusters).Glyphs.Length.Should().Be(clusters.Length);

    private static PdfGlyphRun RunOf(int[] clusters) => new(Noto.Face, "abc", [.. clusters.Select(cluster => new PdfGlyph(1, cluster, 0))]);

    [Theory]
    [InlineData(1e9, 1e31, 0, 0, 500, 10_000)]
    [InlineData(1e9, 1e31, 0, 0, 10_000, 0)]
    [InlineData(1e9, 1e31, 0, 0, -10_000, 10_000)]
    [InlineData(0.001, 100, 1e38, 0, 500, 0)]
    [InlineData(0.001, 100, 0, 1e38, 500, 0)]
    public void A_place_no_file_holds_is_refused(double size, double scale, double spacing, double wordSpacing, int advance, int offset)
    {
        var style = Ten.ToBuilder().OfSize(size).ScaleHorizontallyTo(scale).SpaceCharactersBy(spacing).SpaceWordsBy(wordSpacing).Build();

        FluentActions.Invoking(() => Draw(Noto.Run("A", Noto.Glyph('A', 0) with { Advance = advance, OffsetX = offset }), style))
            .Should().Throw<ArgumentException>().WithMessage("*farther*").WithParameterName("run");
    }

    [Theory]
    [InlineData(int.MaxValue)]
    [InlineData(int.MinValue)]
    public void The_farthest_rise_of_the_largest_text_is_one_a_file_holds(int rise) =>
        Draw(Noto.Run("A", Noto.Glyph('A', 0) with { OffsetY = rise }), Ten.ToBuilder().OfSize(1e9).Build()).Lines.Should().ContainSingle(static line => line.EndsWith(" Ts", StringComparison.Ordinal));

    [Fact]
    public void A_long_run_is_shown_by_several_operators_and_stays_in_its_place()
    {
        var a = Noto.Glyph('A', 0);

        // PDF/A bounds a string and an array: an operator shows 1,024 glyphs at most.
        var run = Noto.Run(new string('A', 1030), [.. Enumerable.Range(0, 1030).Select(i => a with { Cluster = i, Advance = a.Advance - 5 })]);

        var shown = Draw(run, Ten).Lines.Where(text => text.EndsWith("TJ", StringComparison.Ordinal));

        shown.Should().Equal("[" + string.Join(" 5", Enumerable.Repeat("(\0\u0001)", 1024)) + " 5] TJ", "[" + string.Join(" 5", Enumerable.Repeat("(\0\u0001)", 6)) + "] TJ");
    }

    [Fact]
    public void An_operator_split_inside_marked_content_keeps_the_rise_and_what_rounding_left()
    {
        // Each glyph is a third of a thousandth behind: one adjustment in three.
        var program = new TestFace(FontFile.Sound().With("head", FontFile.Head(unitsPerEm: 3000)).ToArray());
        var glyph = program.Glyph('A', 0);
        var width = (int)Math.Round(glyph.Advance / 3d, MidpointRounding.AwayFromZero);
        var run = program.Run("A", [.. Enumerable.Repeat(glyph with { Advance = (3 * width) + 1, OffsetY = 300 }, 1030)]);

        var lines = Draw(run, Ten, program).Lines;

        lines.Where(line => line.EndsWith("TJ", StringComparison.Ordinal)).Should().HaveCount(2);
        lines.Where(line => line.EndsWith("BDC", StringComparison.Ordinal) || line == "EMC" || line.EndsWith("Ts", StringComparison.Ordinal))
            .Should().Equal("1 Ts", "/Span <</ActualText (A)>> BDC", "EMC");
        lines.Sum(line => line.Split("-1").Length - 1).Should().Be(343, "1,029 thirds before the last glyph");
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(4)]
    public void A_report_names_a_face_as_its_font_does(int length)
    {
        var name = new string('明', length);
        var source = new TestFace(FontFile.Sound().With("name", FontFile.Name((3, 1, 0x409, 1, name))).ToArray());

        var (file, report) = Generate(new PdfGlyphRun(source.Face, "字", [new PdfGlyph(0, 0, 600)]), Ten, new PdfGenerationOptions { Compress = false }, source);

        report.Diagnostics.Should().ContainSingle().Which.Diagnostic.Message.Should().StartWith($"The font {name[..Math.Min(length, 120)]} has no glyph for U+5B57");
        Encoding.Latin1.GetString(file).Should().MatchRegex("/BaseFont /[A-Z]{6}\\+Font\\b", "a name of the file has none of these characters");
    }

    [Fact]
    public void A_report_says_that_a_face_has_no_name()
    {
        var source = new TestFace(FontFile.Sound().Without("name").ToArray());

        var (_, report) = Generate(new PdfGlyphRun(source.Face, "字", [new PdfGlyph(0, 0, 600)]), Ten, new PdfGenerationOptions(), source);

        report.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Diagnostic.Message.StartsWith("The font without a name has no glyph for U+5B57", StringComparison.Ordinal));
    }

    [Fact]
    public void A_language_goes_around_the_run() =>
        Draw(Noto.Run("A"), Ten.ToBuilder().InLanguage((PdfLanguage)"fr").Build()).Lines.Should().ContainInOrder("/Span <</Lang (fr)>> BDC", "BT", "ET", "EMC");

    [Fact]
    public void Glyphs_left_by_a_text_refused_halfway_are_not_drawn_with_the_next()
    {
        using var output = new MemoryStream();
        var document = new GeneratedDocument(output, new PdfGenerationOptions { Compress = false }, Noto);
        var content = document.AddPage(PdfPageSize.A4).Content;
        var face = document.FaceOf(Noto.Face);
        var run = Noto.Run("AB");
        content.BeginText().SetFont(document.ReferenceTo(face.Font), 10);

        // The second is moved, which has the first held apart.
        document.Glyphs.Begin(content, face, Ten, 1);
        document.Glyphs.Add("A", run.Glyphs[..1], isSpace: false);
        document.Glyphs.Add("B", [run.Glyphs[1] with { OffsetX = 50 }], isSpace: false);
        document.Glyphs.Begin(content, face, Ten, 1);
        document.Glyphs.Add("B", run.Glyphs[1..], isSpace: false);
        document.Glyphs.End();
        content.EndText();
        _ = document.Finish(cancellationToken: TestContext.Current.CancellationToken);

        Encoding.Latin1.GetString(output.ToArray()).Should().Contain("[(\0\u0002)] TJ").And.NotContain("[(\0\u0001");
    }

    [Fact]
    public void A_form_that_is_shared_is_written_once_for_those_that_are_the_same_to_the_last_byte()
    {
        using var output = new MemoryStream();
        var document = new GeneratedDocument(output, PdfGenerationOptions.Default, Noto);
        var (small, large) = (new PdfRectangle(0, 0, 10, 10), new PdfRectangle(0, 0, 20, 10));

        var first = document.AddSharedForm(small, canvas => canvas.Content.Rectangle(0, 0, 5, 5).Fill());

        document.AddSharedForm(small, canvas => canvas.Content.Rectangle(0, 0, 5, 5).Fill()).Should().BeSameAs(first);
        document.AddSharedForm(small, canvas => canvas.Content.Rectangle(0, 0, 5, 6).Fill()).Should().NotBeSameAs(first);
        document.AddSharedForm(large, canvas => canvas.Content.Rectangle(0, 0, 5, 5).Fill()).Should().NotBeSameAs(first);
        document.AddForm(small, canvas => canvas.Content.Rectangle(0, 0, 5, 5).Fill()).Should().NotBeSameAs(first, "what a caller asks for is its own");
        document.AddPage(PdfPageSize.A4).Content.DrawForm(first);
        document.Finish(cancellationToken: TestContext.Current.CancellationToken).Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_page_and_a_form_draw_a_run_alike_with_the_same_font()
    {
        var run = Noto.Run("AB");
        using var output = new MemoryStream();
        var document = new GeneratedDocument(output, new PdfGenerationOptions { Compress = false }, Noto);
        var form = document.AddForm(new PdfRectangle(0, 0, 200, 100), canvas => canvas.DrawGlyphs(run, 10, 20, Ten));
        var page = document.AddPage(PdfPageSize.A4);
        page.DrawGlyphs(run, 10, 20, Ten);
        page.Content.DrawForm(form);
        _ = document.Finish(cancellationToken: TestContext.Current.CancellationToken);

        var file = Encoding.Latin1.GetString(output.ToArray());

        file.Split("[(\0\u0001\0\u0002)] TJ").Should().HaveCount(3);
        file.Split("/Subtype /Type0").Should().HaveCount(2);
        file.Split("/FontFile2").Should().HaveCount(2);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0x100)] // No subset is allowed.
    public void A_face_is_embedded_once_and_the_page_says_the_texts_past_its_room(int permissions)
    {
        const int Count = 65_540;
        var source = new TestFace(FontFile.Sound().With("OS/2", FontFile.Os2(type: permissions)).ToArray());
        var text = string.Concat(Enumerable.Range(0, Count).Select(i => char.ConvertFromUtf32(0x20000 + i)));
        var run = new PdfGlyphRun(source.Face, text, [.. Enumerable.Range(0, Count).Select(i => new PdfGlyph(1, 2 * i, source.Glyph('A', 0).Advance))]);

        var (file, _) = Generate(run, Ten, new PdfGenerationOptions { Compress = false }, source);

        var written = Encoding.Latin1.GetString(file);
        written.Split("/FontFile2").Should().HaveCount(2);

        // The font has 65,535 numbers, of which 99 are kept for the glyphs the run does not draw.
        written.Split("/ActualText").Should().HaveCount(1 + Count - (65_535 - 99));
    }

    [Fact]
    public void A_missing_character_is_still_extracted_from_a_face_that_has_no_number_left()
    {
        var source = new TestFace(FontFile.Sound().Without("loca").With("maxp", FontFile.Words(0, 0x5000, 65_535)).With("loca", new byte[2 * 65_536]).ToArray());
        source.Face.GlyphCount.Should().Be(65_535);
        var run = new PdfGlyphRun(source.Face, "字字", [new PdfGlyph(0, 0, 600), new PdfGlyph(0, 1, 600)]);

        var (file, _) = Generate(run, Ten, new PdfGenerationOptions { Compress = false }, source);

        var written = Encoding.Latin1.GetString(file);
        written.Split("/FontFile2").Should().HaveCount(2);
        written.Split("/ActualText").Should().HaveCount(3);
    }

    [Fact]
    public void A_glyph_past_what_the_guards_allow_is_refused_before_anything_is_written()
    {
        var charstring = CffFile.Code("0 0 rmoveto " + string.Concat(Enumerable.Repeat("1 1 rlineto ", 100)) + "endchar");
        var source = new TestFace(new CffFile { Glyphs = [CffFile.Code("endchar"), charstring] }.ToArray(), new PdfLimitGuard(PdfReaderLimits.Default with { MaxCharstringOperations = 50 }, true));
        using var output = new MemoryStream();
        var document = new GeneratedDocument(output, new PdfGenerationOptions { Compress = false }, source);
        var page = document.AddPage(PdfPageSize.A4);

        FluentActions.Invoking(() => page.DrawGlyphs(new PdfGlyphRun(source.Face, "A", [new PdfGlyph(1, 0, 500)]), 72, 700, Ten)).Should().Throw<PdfLimitExceededException>();
        page.DrawGlyphs(new PdfGlyphRun(source.Face, "A", [new PdfGlyph(0, 0, 500)]), 72, 700, Ten);
        _ = document.Finish(cancellationToken: TestContext.Current.CancellationToken);

        Encoding.Latin1.GetString(output.ToArray()).Split("BT\n").Should().HaveCount(2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_same_runs_give_the_same_bytes(bool compress)
    {
        var options = new PdfGenerationOptions { Compress = compress };

        Written().Should().Equal(Written());

        byte[] Written()
        {
            var shaped = new ShapedRuns();
            using var output = new MemoryStream();
            var document = new GeneratedDocument(output, options, shaped);
            var page = document.AddPage(PdfPageSize.A4);

            foreach (var run in shaped.Runs)
            {
                page.DrawGlyphs(run, 72, 700, Ten);
            }

            document.Finish(cancellationToken: TestContext.Current.CancellationToken).Diagnostics.Should().BeEmpty();
            return output.ToArray();
        }
    }

    private static string Shown(PdfGlyphRun run, TestFace? source = null, PdfTextStyle? style = null, int? line = null)
    {
        var shown = Draw(run, style ?? Ten, source).Lines.Where(text => text.EndsWith("TJ", StringComparison.Ordinal)).ToArray();
        return line is { } index ? shown[index] : shown.Should().ContainSingle().Subject;
    }

    private static IEnumerable<double> Adjustments(string shown) =>
        System.Text.RegularExpressions.Regex.Matches(shown, @"\) (-?[\d.]+)\(").Select(match => double.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));

    private static (string[] Lines, string[] Characters) Draw(PdfGlyphRun run, PdfTextStyle style, TestFace? source = null)
    {
        var (file, report) = Generate(run, style, new PdfGenerationOptions { Compress = false }, source);
        report.Diagnostics.Should().BeEmpty();
        using var document = new PdfReader().Open(file);
        var page = document.Pages[(PdfPageIndex)0];
        var content = page.Dictionary.Get(PdfName.Contents).Should().BeOfType<PdfStream>().Subject;
        var fonts = page.Resources.Get(PdfName.Font).AsDictionary()!;
        var font = fonts.Get(fonts.Keys.Should().ContainSingle().Subject).AsDictionary()!;
        var characters = font.Get(PdfName.Get("ToUnicode")).Should().BeOfType<PdfStream>().Subject;
        return (Lines(content), Lines(characters));

        static string[] Lines(PdfStream stream) => Encoding.Latin1.GetString(stream.Decode().Span).Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    private static (byte[] File, PdfOperationReport Report) Generate(PdfGlyphRun run, PdfTextStyle style, PdfGenerationOptions options, TestFace? source = null)
    {
        using var output = new MemoryStream();
        var document = new GeneratedDocument(output, options, source ?? Noto);
        document.AddPage(PdfPageSize.A4).DrawGlyphs(run, 72, 700, style);
        var report = document.Finish(cancellationToken: TestContext.Current.CancellationToken);
        return (output.ToArray(), report);
    }

    /// <summary>One face of a test font, and what opens it.</summary>
    private sealed class TestFace(byte[] font, PdfLimitGuard? guard = null) : IFontProgramSource
    {
        private readonly PdfFontProgram _program = FontPrograms.Open(font).Program;

        public TestFace(string file)
            : this(TestFonts.Read(file))
        {
        }

        public PdfFontFace Face => field ??= _program.ReadFace();

        public OpenedFont Open(PdfFontFace face) =>
            ReferenceEquals(face, Face) ? Opened(PdfFileSource.FromMemory(font), new PdfDiagnostics()) : throw new ArgumentException("Another source's.", nameof(face));

        private OpenedFont Opened(PdfFileSource source, PdfDiagnostics diagnostics) => new(PdfFontProgram.Open(source, guard ?? PdfLimitGuard.Default, diagnostics), diagnostics, source);

        public PdfGlyph Glyph(char character, int cluster)
        {
            var glyph = _program.GlyphOf(character);
            glyph.Should().BePositive();
            return new PdfGlyph(glyph, cluster, _program.AdvanceOf(glyph));
        }

        public PdfGlyphRun Run(string text, params PdfGlyph[] glyphs) =>
            new(Face, text, glyphs.Length > 0 ? glyphs : [.. text.Select(Glyph)]);
    }
}
