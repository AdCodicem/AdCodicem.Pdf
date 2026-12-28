using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Fonts.Embedding;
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
    }

    [Fact]
    public void A_face_the_document_was_not_given_is_refused()
    {
        var run = new PdfGlyphRun(new TestFace(TestFonts.NotoSans).Face, "A", new PdfGlyph(1, 0, 1));

        FluentActions.Invoking(() => Generate(run, Ten, new PdfGenerationOptions())).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new PdfGenerator().Begin(new MemoryStream()).AddPage(PdfPageSize.A4).DrawGlyphs(run, 0, 0, Ten))
            .Should().Throw<ArgumentException>().WithMessage("*not one of the fonts*");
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
    [InlineData(1, -1, "*character at -1*")]
    [InlineData(1, 2, "*character at 2*")]
    public void A_glyph_or_a_cluster_there_is_none_of_is_refused(int glyph, int cluster, string message) =>
        FluentActions.Invoking(() => new PdfGlyphRun(Noto.Face, "ab", new PdfGlyph(glyph, cluster, 0))).Should().Throw<ArgumentException>().WithMessage(message);

    [Fact]
    public void Clusters_that_go_both_ways_are_refused() =>
        FluentActions.Invoking(() => new PdfGlyphRun(Noto.Face, "abc", new PdfGlyph(1, 0, 0), new PdfGlyph(1, 2, 0), new PdfGlyph(1, 1, 0)))
            .Should().Throw<ArgumentException>().WithMessage("*both ways*");

    [Theory]
    [InlineData(1e38, 0, 10_000, 0)]
    [InlineData(1e38, 0, 0, 10_000)]
    [InlineData(0.001, 1e38, 0, 0)]
    public void A_place_no_file_holds_is_refused(double size, double spacing, int offset, int rise)
    {
        var style = Ten.ToBuilder().OfSize(size).SpaceCharactersBy(spacing).Build();

        FluentActions.Invoking(() => Draw(Noto.Run("A", Noto.Glyph('A', 0) with { OffsetX = offset, OffsetY = rise }), style))
            .Should().Throw<ArgumentException>().WithMessage("*farther*").WithParameterName("run");
    }

    [Fact]
    public void A_run_longer_than_the_first_buffer_is_shown_whole()
    {
        var a = Noto.Glyph('A', 0);

        // Every glyph is moved, so that the pieces hold codes of the buffer before it grew.
        var run = Noto.Run(new string('A', 700), [.. Enumerable.Range(0, 700).Select(i => a with { Cluster = i, Advance = a.Advance - 5 })]);

        Shown(run).Should().Be("[" + string.Join(" 5", Enumerable.Repeat("(\0\u0001)", 700)) + "] TJ");
    }

    [Fact]
    public void A_language_goes_around_the_run() =>
        Draw(Noto.Run("A"), Ten.ToBuilder().InLanguage("fr").Build()).Lines.Should().ContainInOrder("/Span <</Lang (fr)>> BDC", "BT", "ET", "EMC");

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

    [Fact]
    public void A_font_that_is_full_is_followed_by_another_of_the_same_face()
    {
        // A glyph has a number for each text it stands for: 65,535 numbers, less that of .notdef, are fewer than the texts here.
        const int Count = 65_540;
        var source = new TestFace(FontFile.Sound().ToArray());
        var text = string.Concat(Enumerable.Range(0, Count).Select(i => char.ConvertFromUtf32(0x20000 + i)));
        var run = new PdfGlyphRun(source.Face, text, [.. Enumerable.Range(0, Count).Select(i => new PdfGlyph(1, 2 * i, source.Glyph('A', 0).Advance))]);

        var (file, _) = Generate(run, Ten, new PdfGenerationOptions(), source);

        using var document = new PdfReader().Open(file);
        var page = document.Pages[(PdfPageIndex)0];
        var fonts = page.Resources.Get(PdfName.Font).AsDictionary()!;
        fonts.Keys.Should().HaveCount(2);
        var content = Encoding.Latin1.GetString(page.Dictionary.Get(PdfName.Contents).Should().BeOfType<PdfStream>().Subject.Decode().Span);
        content.Split(" Tf").Should().HaveCount(3);
        content.Split("BT\n").Should().HaveCount(2, "the run stays one text object");
        fonts.Keys.Select(key => Encoding.Latin1.GetString(fonts.Get(key).AsDictionary()!.Get(PdfName.Get("ToUnicode")).Should().BeOfType<PdfStream>().Subject.Decode().Span))
            .Should().ContainSingle(map => map.Contains("<0006> ", StringComparison.Ordinal) && !map.Contains("<0007> ", StringComparison.Ordinal), "six texts are left to the second");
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
    private sealed class TestFace(byte[] font) : IFontProgramSource
    {
        private readonly PdfFontProgram _program = FontPrograms.Open(font).Program;

        public TestFace(string file)
            : this(TestFonts.Read(file))
        {
        }

        public PdfFontFace Face => field ??= _program.ReadFace();

        public PdfFontProgram Open(PdfFontFace face, PdfDiagnostics diagnostics) =>
            ReferenceEquals(face, Face) ? FontPrograms.Open(font).Program : throw new ArgumentException("Another source's.", nameof(face));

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
