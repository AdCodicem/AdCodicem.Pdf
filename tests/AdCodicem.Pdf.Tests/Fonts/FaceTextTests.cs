using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Unicode;
using FsCheck;
using FsCheck.Fluent;
using NSubstitute;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>A text drawn with the fonts registered: its lines, its faces, what stands for a character none has, and what the document says of it.</summary>
public class FaceTextTests
{
    private static readonly PdfFamilyTextFont LatinFont = PdfTextFont.OfFamily((PdfFontFamily)"Latin");
    private static readonly PdfTextStyle Latin = Style("Latin");

    private static readonly Lazy<PdfFontRegistry> Noto = new(() => new PdfFontRegistry(options => options
        .AddFont(TestFonts.PathOf(TestFonts.NotoSansLatin)).AddFont(TestFonts.PathOf(TestFonts.NotoSans)).AddFont(TestFonts.PathOf(TestFonts.NotoSansCjk)).AddFont(TestFonts.PathOf(TestFonts.Stix))));

    [Fact]
    public void Each_part_of_a_text_is_drawn_in_the_face_that_has_it_and_the_parts_follow_one_another()
    {
        var (shown, report) = Draw(RegistryOf(("Latin", "ab "), ("Russian", "вг")), page => page.DrawText("ab вг a", 72, 700, Latin));

        shown.Select(part => (part.Text, part.X, part.End)).Should().Equal(("ab ", 72, 87.06), ("вг", 87.06, 97.09), (" a", 97.09, 107.13));
        shown.Should().OnlyContain(part => part.Y == 700 && part.Mode == 0 && part.Lean == 0);
        var said = report.Diagnostics.Select(reported => reported.Diagnostic).Should().ContainSingle().Subject;
        (said.Code, said.Severity).Should().Be((PdfDiagnosticCode.TextFallbackUsed, PdfDiagnosticSeverity.Information));
        said.Message.Should().Be("The font Russian draws U+0432, U+0433, which no font the style asks for has.");
    }

    [Fact]
    public void A_fallback_is_said_once_for_each_font_and_never_for_what_every_script_shares()
    {
        var registry = RegistryOf(("Latin", "a ,"), ("Russian", "вг ,"), ("Greek", "α"));

        var (_, report) = Draw(registry, page =>
        {
            page.DrawText("a в, г", 72, 700, Latin);
            page.DrawText("вα", 72, 600, Latin);
            page.DrawText("вг", 72, 500, Style("Russian"));
        });

        report.Diagnostics.Select(reported => reported.Diagnostic).Select(said => said.Message).Should().Equal(
            "The font Russian draws U+0432 (2 times), U+0433, which no font the style asks for has.",
            "The font Greek draws U+03B1, which no font the style asks for has.");
    }

    [Theory]
    [InlineData("ab ab ab", 11, "ab|ab|ab")]
    [InlineData("ab ab ab", 26, "ab ab|ab")]
    [InlineData("ab\nab\r\n\nab", 200, "ab|ab||ab")]
    [InlineData("abab", 11, "ab|ab")]
    [InlineData("ab  ab", 11, "ab|ab")]
    [InlineData("вг ab", 11, "вг|ab")]
    [InlineData("a\u00A0b ab", 16, "a\u00A0b|ab")]
    public void A_block_breaks_its_lines_as_with_a_standard_font(string text, double width, string expected)
    {
        var (shown, _) = Draw(RegistryOf(("Latin", "ab \u00A0вг")), page =>
            page.DrawText(text, new PdfRectangle(100, 100, 100 + width, 700), Latin).Remaining.Length.Should().Be(0));

        var lines = expected.Split('|');
        shown.Select(part => part.Text.TrimEnd()).Should().Equal(lines.Where(line => line.Length > 0));
        shown.Select(part => part.X).Should().OnlyContain(x => x == 100);
        shown.Select(part => part.Y).Should().BeInDescendingOrder().And.OnlyHaveUniqueItems();
    }

    [Fact]
    public void What_a_block_leaves_over_is_drawn_on_from_there()
    {
        var registry = RegistryOf(("Latin", "ab "), ("Russian", "вг"));
        var text = string.Join(' ', Enumerable.Range(0, 60).Select(i => i % 3 == 0 ? "вг" : "ab"));

        var drawn = new List<string>();
        var (file, _) = GeneratedText.Generate(
            document =>
            {
                for (var left = text.AsMemory(); !left.IsEmpty;)
                {
                    left = document.AddPage(PdfPageSize.A4).DrawText(left, new PdfRectangle(0, 0, 60, 40), Latin).Remaining;
                }
            },
            fonts: registry);

        using var document = new PdfReader().Open(file);
        document.Pages.Count.Should().BeGreaterThan(3);

        for (var page = 0; page < document.Pages.Count; page++)
        {
            drawn.AddRange(ShownText.Of(file, page).Select(part => part.Text));
        }

        string.Concat(drawn).Replace(" ", "", StringComparison.Ordinal).Should().Be(text.Replace(" ", "", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(PdfTextAlignment.Left, 100)]
    [InlineData(PdfTextAlignment.Center, 144.985)]
    [InlineData(PdfTextAlignment.Right, 189.97)]
    public void A_block_is_aligned_and_its_lines_stand_by_the_shape_of_the_first_face(PdfTextAlignment alignment, double x)
    {
        var registry = RegistryOf(("Latin", "ab"), ("Russian", "вг"));
        var face = registry.Faces[0];

        var (shown, _) = Draw(registry, page => page.DrawText("ab", new PdfRectangle(100, 100, 200, 300), Latin, new PdfTextBlockOptions { Alignment = alignment, LineSpacing = 2 }));

        shown.Should().ContainSingle().Which.X.Should().BeApproximately(x, 0.0001);
        var (above, under) = (face.Ascender / 100d, -face.Descender / 100d);
        shown[0].Y.Should().BeApproximately(300 - ((20 - above - under) / 2) - above, 0.0001);
    }

    [Theory]
    [InlineData(0, 0, 100)]
    [InlineData(1.5, 0, 100)]
    [InlineData(0, 4, 100)]
    [InlineData(0.5, 3, 80)]
    public void A_text_is_as_long_drawn_as_the_registry_measures_it(double characters, double words, double scale)
    {
        const string Text = "a b\u202Fa\tвг ж\u00A0b\u00ADa";
        var style = Latin with { CharacterSpacing = characters, WordSpacing = words, HorizontalScale = scale };
        var registry = RegistryOf(("Latin", "ab \u00A0"), ("Russian", "вг"));

        var measured = registry.Measure(Text, style);
        var (shown, _) = Draw(registry, page => page.DrawText(Text, 0, 700, style));

        // The spacing after the last character is not part of the text's length.
        shown[^1].End.Should().BeApproximately(measured + (characters * scale / 100), 0.001);

        // The space under a box is stretched to its width, to a few thousandths of a point.
        shown.Zip(shown.Skip(1)).Should().OnlyContain(pair => Math.Abs(pair.First.End + (pair.First.Text.EndsWith(' ') ? words * scale / 100 : 0) - pair.Second.X) < 0.01);
    }

    [Theory]
    [InlineData("a\u202Fb", "a\u202Fb")]
    [InlineData("a\tb", "a b")]
    [InlineData("a\nb", "a b")]
    [InlineData("a \u00ADb", "a \u00ADb")]
    [InlineData("a\t\u00ADb", "a \u00ADb")]
    [InlineData("a\u00ADb", "a\u00ADb")]
    [InlineData("a\u200Bb\u200D", "a\u200Bb\u200D")]
    [InlineData("\u00ADab", "ab")]
    [InlineData("e\u0301", "e\u0301")]
    [InlineData("\u00E9", "\u00E9")]
    public void What_is_extracted_is_what_was_written(string text, string expected)
    {
        var (shown, report) = Draw(RegistryOf(("Latin", "ab é")), page => page.DrawText(text, 72, 700, Latin));

        string.Concat(shown.Select(part => part.Text)).Should().Be(expected);
        report.Diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("ế", "e\u0302\u0301", 3)]
    [InlineData("ế", "ê\u0301", 2)]
    [InlineData("e\u0301", "e\u0301", 2)]
    [InlineData("각", "\u1100\u1161\u11A8", 3)]
    public void A_letter_no_face_has_whole_is_drawn_with_its_accents_apart(string text, string characters, int glyphs)
    {
        var registry = RegistryOf(("Latin", characters));
        registry.Resolve(text, LatinFont).Should().ContainSingle().Which.IsMissing.Should().BeFalse();

        var (shown, report) = Draw(registry, page => page.DrawText(text, 0, 700, Latin));

        report.Diagnostics.Select(reported => reported.Diagnostic).Where(said => said.Code == PdfDiagnosticCode.TextCodePointNotCovered).Should().BeEmpty();
        shown.Should().ContainSingle().Which.Text.Should().Be(text);
        shown[0].Codes.Should().HaveCount(glyphs);
        shown[0].End.Should().BeApproximately(registry.Measure(text, Latin), 0.0001);
    }

    [Fact]
    public void A_letter_is_drawn_whole_by_another_font_before_it_is_taken_apart()
    {
        var registry = RegistryOf(("Latin", "e\u0302\u0301"), ("Vietnamese", "ế"));

        registry.Resolve("ế", LatinFont).Should().ContainSingle().Which.Face.Family.Should().Be((PdfFontFamily)"Vietnamese");
        RegistryOf(("Other", "e\u0302\u0301"), ("Latin", "e\u0302\u0301")).Resolve("ế", LatinFont)[0].Face.Family.Should().Be((PdfFontFamily)"Latin");
        RegistryOf(("Latin", "e\u0302")).Resolve("ế", LatinFont)[0].IsMissing.Should().BeTrue();
    }

    [Theory]
    [InlineData(nameof(ConformanceTarget.None), false)]
    [InlineData(nameof(ConformanceTarget.PdfA1b), false)]
    [InlineData(nameof(ConformanceTarget.PdfA2u), true)]
    [InlineData(nameof(ConformanceTarget.PdfUA1), true)]
    public void A_character_no_face_has_is_a_box_that_says_what_it_is(string target, bool isDrawn)
    {
        var registry = new PdfFontRegistry(options => options.AddFont(TestFonts.PathOf(TestFonts.NotoSans)));
        var options = new PdfGenerationOptions { Compress = false, Target = Enum.Parse<ConformanceTarget>(target) };

        var (file, report) = GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4).DrawText("a漢b 漢", 72, 700, Style("Noto Sans")), options, registry);

        var shown = ShownText.Of(file);
        string.Concat(shown.Select(part => part.Text)).Should().Be("a漢b 漢");
        shown.Should().HaveCount(isDrawn ? 4 : 1);
        GeneratedText.Content(file).Count(line => line.EndsWith(" re", StringComparison.Ordinal)).Should().Be(isDrawn ? 2 : 0);
        shown.Zip(shown.Skip(1)).Should().OnlyContain(pair => Math.Abs(pair.First.End - pair.Second.X) < 0.02);
        shown[^1].End.Should().BeApproximately(72 + registry.Measure("a漢b 漢", Style("Noto Sans")), 0.02);
        var said = report.Diagnostics.Select(reported => reported.Diagnostic).Where(said => said.Code == PdfDiagnosticCode.TextCodePointNotCovered).Should().ContainSingle().Subject;
        said.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        said.Message.Should().Contain("U+6F22 (2 times)");
    }

    [Fact]
    public void A_box_is_drawn_where_the_glyph_a_face_has_for_one_shows_nothing()
    {
        var blank = FaceFile.Of("Latin", "ab ").With("hmtx", new byte[4 * FontFile.GlyphCount]);
        var registry = new PdfFontRegistry(options => options.AddFont(blank.ToArray()));

        var (file, _) = GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4).DrawText("Ж", 0, 700, Latin), fonts: registry);

        GeneratedText.Content(file).Should().Contain("0.75 700 4.5 6.6 re");
        registry.Measure("Ж", Latin).Should().Be(6);
    }

    [Fact]
    public void A_missing_character_is_refused_where_the_options_ask_for_it_and_nothing_is_written()
    {
        var options = new PdfGenerationOptions { Compress = false, MissingCharacters = PdfMissingCharacterPolicy.Refuse };

        var (file, report) = GeneratedText.Generate(
            document =>
            {
                var page = document.AddPage(PdfPageSize.A4);
                FluentActions.Invoking(() => page.DrawText("aЖ", 72, 700, Latin)).Should().Throw<ArgumentException>().WithMessage("No font registered has a glyph for U+0416*");
                page.DrawText("a", 72, 700, Latin);
            },
            options,
            RegistryOf(("Latin", "a")));

        ShownText.Of(file).Should().ContainSingle().Which.Text.Should().Be("a");
        report.Diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("1\uFE0F\u20E3", "1", "", "U+20E3", "U+20E3")]
    [InlineData("\u0E01\u0301", "\u0301", "", "U+0E01", "U+0E01")]
    [InlineData("\u0E01\u0301", "a", "\u0301", "U+0301, U+0E01", "U+0E01")]
    [InlineData("1\uFE0F\u20E3", "1", "\u20E3", "U+20E3", "U+0031, U+20E3 together")]
    public void Of_characters_seen_as_one_those_the_font_has_are_not_said_to_be_missing(string text, string first, string other, string reported, string refused)
    {
        var registry = other.Length == 0 ? RegistryOf(("Latin", first)) : RegistryOf(("Latin", first), ("Other", other));

        Draw(registry, page => page.DrawText(text, 0, 0, Latin)).Report.Diagnostics.Should().ContainSingle()
            .Which.Diagnostic.Message.Should().StartWith($"The font Latin has no glyph for {reported}: ");
        GeneratedText.Generate(
            document => FluentActions.Invoking(() => document.AddPage(PdfPageSize.A4).DrawText(text, 0, 0, Latin)).Should().Throw<ArgumentException>()
                .WithMessage($"No font registered has a glyph for {refused}, and*"),
            new PdfGenerationOptions { MissingCharacters = PdfMissingCharacterPolicy.Refuse },
            registry);
    }

    [Fact]
    public void Of_a_cluster_a_shaper_gave_the_glyph_of_a_missing_character_only_what_the_font_lacks_is_named()
    {
        var registry = RegistryOf(("Latin", "1"));
        var run = new PdfGlyphRun(registry.Faces[0], "1\u20E3", [new PdfGlyph(1, 0, 500), new PdfGlyph(0, 0, 500)]);

        Draw(registry, page => page.DrawGlyphs(run, 0, 0, Latin)).Report.Diagnostics.Should().ContainSingle()
            .Which.Diagnostic.Message.Should().StartWith("The font Latin has no glyph for U+20E3: ");
        GeneratedText.Generate(
            document => FluentActions.Invoking(() => document.AddPage(PdfPageSize.A4).DrawGlyphs(run, 0, 0, Latin)).Should().Throw<ArgumentException>()
                .WithMessage("The run draws U+20E3 by*"),
            new PdfGenerationOptions { MissingCharacters = PdfMissingCharacterPolicy.Refuse },
            registry);
    }

    [Fact]
    public void A_bold_no_font_has_is_drawn_thicker_and_an_oblique_slanted()
    {
        var registry = RegistryOf(("Latin", "ab"));
        var style = PdfTextStyle.CreateBuilder().InFamily((PdfFontFamily)"Latin").OfSize(30).Bold().Italic().Colored(new PdfRgbColor(1, 0, 0)).Build();

        var (file, report) = GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4).DrawText("ab", 72, 700, style), fonts: registry);

        var shown = ShownText.Of(file).Should().ContainSingle().Subject;
        (shown.Mode, shown.X, shown.Y).Should().Be((2, 72, 700));
        shown.Lean.Should().BeApproximately(Math.Tan(14 * Math.PI / 180), 0.0001);
        GeneratedText.Content(file).Should().Contain("1 0 0 RG").And.Contain("1 0 0 rg").And.Contain("1 w");
        report.Diagnostics.Select(reported => reported.Diagnostic).Select(said => (said.Code, said.Severity)).Should().Equal(
            (PdfDiagnosticCode.TextStyleSynthesized, PdfDiagnosticSeverity.Information), (PdfDiagnosticCode.TextStyleSynthesized, PdfDiagnosticSeverity.Information));
        report.Diagnostics.Select(reported => reported.Diagnostic).Select(said => said.Message).Should().Equal("The font Latin is drawn bolder than it is, for a style that asks for a bold it is not.", "The font Latin is drawn slanted, for a style that asks for an italic or an oblique it is not.");
    }

    [Fact]
    public void Nothing_is_imitated_where_the_style_refuses_it_a_face_has_it_or_nothing_shows()
    {
        var registry = new PdfFontRegistry(options => options.AddFont(FaceFile.Of("Latin", "ab").ToArray()).AddFont(FaceFile.Of("Strong", "ab", 700, selection: 1).ToArray()));

        var (shown, report) = Draw(registry, page =>
        {
            page.DrawText("a", 0, 700, Style("Latin").ToBuilder().Bold().Italic().RefuseSynthesis().Build());
            page.DrawText("a", 0, 600, Style("Strong").ToBuilder().Bold().Italic().Build());
            page.DrawText("a", 0, 500, Style("Latin").ToBuilder().Bold().Invisible().Build());
        });

        shown.Select(part => (part.Mode, part.Lean)).Should().Equal((0, 0), (0, 0), (3, 0));
        report.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_text_goes_from_a_bold_face_to_an_imitated_one_and_back()
    {
        var registry = new PdfFontRegistry(options => options.AddFont(FaceFile.Of("Latin", "a", 700).ToArray()).AddFont(FaceFile.Of("Russian", "в").ToArray()));

        var (shown, _) = Draw(registry, page =>
        {
            page.DrawText("aвa", 0, 700, Latin.ToBuilder().Bold().Build());
            page.DrawText("a", 0, 600, Latin);
        });

        shown.Select(part => part.Mode).Should().Equal(0, 2, 0, 0);
    }

    [Fact]
    public void An_outlined_text_goes_from_an_imitated_bold_face_to_a_bold_one()
    {
        var registry = new PdfFontRegistry(options => options.AddFont(FaceFile.Of("Latin", "a", 700).ToArray()).AddFont(FaceFile.Of("Russian", "в").ToArray()));

        var (file, _) = GeneratedText.Generate(
            document => document.AddPage(PdfPageSize.A4).DrawText("aвa", 0, 700, Latin.ToBuilder().Bold().Outlined().Build()), fonts: registry);

        GeneratedText.Content(file).Where(line => line.EndsWith(" w", StringComparison.Ordinal)).Should().Equal("0.3333 w", "0.6667 w", "0.3333 w");
    }

    [Fact]
    public void An_outlined_text_imitates_a_bold_with_a_thicker_line()
    {
        var (file, _) = GeneratedText.Generate(
            document => document.AddPage(PdfPageSize.A4).DrawText("a", 0, 700, Latin.ToBuilder().OfSize(30).Bold().Outlined().Build()), fonts: RegistryOf(("Latin", "a")));

        ShownText.Of(file).Should().ContainSingle().Which.Mode.Should().Be(1);
        var widths = GeneratedText.Content(file).Where(line => line.EndsWith(" w", StringComparison.Ordinal)).Select(line => double.Parse(line[..^2], CultureInfo.InvariantCulture)).ToArray();
        widths.Should().HaveCount(2);
        widths[1].Should().BeApproximately(2 * widths[0], 0.001);
    }

    [Theory]
    [InlineData("سلام", "Arab")]
    [InlineData("שלום", "Hebr")]
    [InlineData("नमस्ते", "Deva")]
    [InlineData("สวัสดี", "Thai")]
    [InlineData("ᠮᠣᠩ", "Mong")]
    public void A_script_that_needs_shaping_is_drawn_and_said_once(string text, string script)
    {
        var (shown, report) = Draw(RegistryOf(("Latin", string.Concat(text.EnumerateRunes().Distinct()))), page =>
        {
            page.DrawText(text, 72, 700, Latin);
            page.DrawText(text, 72, 600, Latin);
        });

        string.Concat(shown.Select(part => part.Text)).Should().Be(text + text);
        var said = report.Diagnostics.Select(reported => reported.Diagnostic).Should().ContainSingle().Subject;
        (said.Code, said.Severity).Should().Be((PdfDiagnosticCode.TextShapingRequired, PdfDiagnosticSeverity.Warning));
        said.Message.Should().Contain($" {script},");
    }

    [Fact]
    public void A_box_needs_no_shaping() =>
        Draw(RegistryOf(("Latin", "a")), page => page.DrawText("aש", 72, 700, Latin)).Report.Diagnostics.Should().ContainSingle()
            .Which.Diagnostic.Code.Should().Be(PdfDiagnosticCode.TextCodePointNotCovered);

    [Theory]
    [InlineData("Latn", false)]
    [InlineData("Grek", false)]
    [InlineData("Cyrl", false)]
    [InlineData("Hani", false)]
    [InlineData("Hang", false)]
    [InlineData("Zyyy", false)]
    [InlineData("Zinh", false)]
    [InlineData("Armn", false)]
    [InlineData("Ethi", false)]
    [InlineData("Khmr", true)]
    [InlineData("Syrc", true)]
    public void A_script_needs_shaping_or_not(string script, bool expected) =>
        UnicodeScript.NeedsShaping(UnicodeScript.NumberOf(script)).Should().Be(expected);

    [Fact]
    public void A_text_that_reaches_too_far_is_refused_whole()
    {
        var (shown, _) = Draw(RegistryOf(("Latin", "a ")), page =>
        {
            FluentActions.Invoking(() => page.DrawText("aa", 3.4e38, 0, Latin with { Size = (PdfLength)1e9, HorizontalScale = 1e30 })).Should().Throw<ArgumentException>().WithMessage("The text reaches farther*");
            FluentActions.Invoking(() => page.DrawText("a a", 0, 0, Latin with { WordSpacing = 1e35, Size = (PdfLength)1e-3 })).Should().Throw<ArgumentException>().WithMessage("The text reaches farther*");
            page.DrawText("a", 0, 0, Latin);
        });

        shown.Should().ContainSingle();
    }

    [Theory]
    [InlineData("в№5", "U+0035, U+0432, U+2116")]
    [InlineData("№ в", "U+0432, U+2116")]
    [InlineData("a, в", "U+0432")]
    public void What_every_script_shares_is_a_fallback_where_no_font_asked_for_has_it(string text, string expected) =>
        Draw(RegistryOf(("Latin", "a ,"), ("Russian", "в№5 ,")), page => page.DrawText(text, 72, 700, Latin)).Report.Diagnostics.Should().ContainSingle()
            .Which.Diagnostic.Message.Should().Be($"The font Russian draws {expected}, which no font the style asks for has.");

    [Fact]
    public void Of_a_letter_and_its_accent_the_report_names_the_one_that_was_lacking()
    {
        Draw(RegistryOf(("Latin", "x"), ("Other", "x\u0302")), page => page.DrawText("x\u0302", 72, 700, Latin)).Report.Diagnostics.Should().ContainSingle()
            .Which.Diagnostic.Message.Should().Contain("draws U+0302, which");
        GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4).DrawText("x\u0302", 72, 700, GeneratedText.Helvetica), fonts: RegistryOf(("Other", "x\u0302"))).Report.Diagnostics.Should().ContainSingle()
            .Which.Diagnostic.Message.Should().Contain("draws U+0302, which");
    }

    [Fact]
    public void A_character_a_standard_font_lacks_is_drawn_with_a_registered_one_in_its_weight_and_slope()
    {
        var registry = RegistryOf(("Other", "вг"));
        var style = GeneratedText.Helvetica with { Font = PdfTextFont.Standard(PdfStandardFont.HelveticaBoldOblique) };

        var (file, report) = GeneratedText.Generate(
            document =>
            {
                var page = document.AddPage(PdfPageSize.A4);
                page.DrawText("aвгa漢", 72, 700, style);
                page.DrawText("a", 72, 600, style);
            },
            fonts: registry);

        var content = GeneratedText.Content(file);
        string.Join('|', content.Where(line => line.EndsWith(" Tr", StringComparison.Ordinal))).Should().Be("2 Tr|0 Tr");
        content.Count(line => line.EndsWith(" re", StringComparison.Ordinal)).Should().Be(1);
        content.Count(line => line.EndsWith(" Tm", StringComparison.Ordinal)).Should().Be(1);

        // The letter after them starts where they end: Helvetica-BoldOblique's a is 556 wide, and they 501 and 502.
        content.Where(line => line.EndsWith(" Td", StringComparison.Ordinal)).Should().Contain("87.59 700 Td");
        registry.Measure("aвгa", style).Should().BeApproximately(21.15, 0.0001);
        report.Diagnostics.Select(said => said.Diagnostic.Code).Should().BeEquivalentTo(
            [PdfDiagnosticCode.TextCodePointNotCovered, PdfDiagnosticCode.TextFallbackUsed, PdfDiagnosticCode.TextStyleSynthesized, PdfDiagnosticCode.TextStyleSynthesized]);
    }

    [Theory]
    [InlineData(PdfOutputVersion.Pdf20, false)]
    [InlineData(PdfOutputVersion.Pdf17, true)]
    public void A_standard_font_whose_text_a_registered_one_draws_whole_is_not_said_to_be_missing_from_the_file(PdfOutputVersion version, bool isConforming)
    {
        var options = new PdfGenerationOptions { Compress = false, Version = version, Target = isConforming ? ConformanceTarget.PdfA2u : ConformanceTarget.None };

        var (file, report) = GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4).DrawText("вг", 72, 700, GeneratedText.Helvetica), options, RegistryOf(("Other", "вг")));

        report.Diagnostics.Select(said => said.Diagnostic.Code).Should().Equal(PdfDiagnosticCode.TextFallbackUsed);
        Encoding.Latin1.GetString(file).Should().Contain("/FirstChar 32");
    }

    [Theory]
    [InlineData("Helvetica", "Plain")]
    [InlineData("Helvetica-Oblique", "Plain")]
    [InlineData("Times-Italic", "Footed")]
    [InlineData("Courier-Bold", "Even")]
    [InlineData("Symbol", "Plain")]
    public void What_a_standard_font_lacks_is_drawn_in_the_generic_family_it_is_of(string font, string expected)
    {
        var registry = new PdfFontRegistry(options => options
            .AddFont(FaceFile.Of("First", "в").ToArray())
            .AddFont(FaceFile.Of("Plain", "в").ToArray())
            .AddFont(FaceFile.Of("Footed", "в").ToArray())
            .AddFont(FaceFile.Of("Even", "в").ToArray())
            .UseForSansSerif((PdfFontFamily)"Plain")
            .UseForSerif((PdfFontFamily)"Footed")
            .UseForMonospace((PdfFontFamily)"Even"));
        var style = PdfTextStyle.Default with { Font = PdfTextFont.Standard((PdfStandardFont)font) };

        var (_, report) = GeneratedText.Generate(
            document =>
            {
                var page = document.AddPage(PdfPageSize.A4);
                page.DrawText("в", 0, 0, style);
                page.DrawText("в", 0, 50, style);
                page.DrawText("в", 0, 99, style with { Size = (PdfLength)9 });
            },
            fonts: registry);

        report.Diagnostics.Single(said => said.Diagnostic.Code == PdfDiagnosticCode.TextFallbackUsed).Diagnostic.Message.Should().StartWith($"The font {expected} draws U+0432 (3 times)");
    }

    [Fact]
    public void A_bold_text_in_a_standard_font_is_drawn_with_the_bold_font_and_what_it_lacks_with_a_bold_one()
    {
        var (file, report) = GeneratedText.Generate(
            document => document.AddPage(PdfPageSize.A4).DrawText("aв", 72, 700, style => style.UseStandardFont(PdfStandardFont.Helvetica).Bold()),
            fonts: RegistryOf(("Other", "в")));

        System.Text.Encoding.Latin1.GetString(file).Should().Contain("/Helvetica-Bold").And.NotContain("/Helvetica ").And.NotContain("/Helvetica/");
        report.Diagnostics.Select(said => said.Diagnostic.Code).Should().Contain(PdfDiagnosticCode.TextStyleSynthesized);
    }

    [Fact]
    public void A_text_in_a_standard_font_refused_says_that_no_registered_font_has_it_either()
    {
        var options = new PdfGenerationOptions { MissingCharacters = PdfMissingCharacterPolicy.Refuse };

        GeneratedText.Generate(
            document =>
            {
                var page = document.AddPage(PdfPageSize.A4);
                FluentActions.Invoking(() => page.DrawText("aв漢", 0, 0, GeneratedText.Helvetica)).Should().Throw<ArgumentException>()
                    .WithMessage("Neither the font Helvetica nor one registered has a glyph for U+6F22,*");
                FluentActions.Invoking(() => page.DrawText("в", 0, 0, GeneratedText.Helvetica with { WordSpacing = 1e36, Size = (PdfLength)0.001 })).Should().Throw<ArgumentException>()
                    .WithMessage("The text reaches farther*");
                page.DrawText("aв", 0, 0, GeneratedText.Helvetica);
            },
            options,
            RegistryOf(("Other", "в")));
    }

    [Fact]
    public void A_letter_and_an_accent_two_fonts_asked_for_have_apart_are_reported_together() =>
        Draw(RegistryOf(("Latin", "x"), ("Marks", "\u0302"), ("Other", "x\u0302")), page => page.DrawText("x\u0302", 0, 0, PdfTextStyle.Default with { Font = PdfTextFont.OfFamily((PdfFontFamily)"Latin", (PdfFontFamily)"Marks") }))
            .Report.Diagnostics.Should().ContainSingle().Which.Diagnostic.Message.Should().Be("The font Other draws U+0078, U+0302, which no font the style asks for has.");

    [Fact]
    public void An_outlined_text_a_bold_is_imitated_for_has_a_line_twice_as_wide()
    {
        var (file, _) = GeneratedText.Generate(
            document => document.AddPage(PdfPageSize.A4).DrawText("a", 0, 0, Latin with { Font = LatinFont with { Weight = PdfFontWeight.Bold }, Painting = PdfTextPainting.Outlined, Size = (PdfLength)10 }),
            fonts: RegistryOf(("Latin", "a")));

        GeneratedText.Content(file).Where(line => line.EndsWith(" w", StringComparison.Ordinal)).Should().Equal("0.3333 w", "0.6667 w");
    }

    [Fact]
    public void An_imitated_bold_goes_on_after_the_box_of_a_font_without_a_space()
    {
        var options = new PdfGenerationOptions { Compress = false, Target = ConformanceTarget.PdfA2u };

        var (file, _) = GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4).DrawText("aЖb", 0, 0, Latin with { Font = LatinFont with { Weight = PdfFontWeight.Bold } }), options, RegistryOf(("Latin", "ab")));

        ShownText.Of(file).Select(part => part.Mode).Should().Equal(2, 2, 2);
    }

    [Fact]
    public void The_lists_a_long_text_filled_are_let_go()
    {
        var text = new FaceText();
        text.Begin(new string('a', 40_000).AsMemory(), RegistryOf(("Latin", "a")), (PdfFamilyTextFont)Latin.Font, Latin, drawsBoxes: true);
        text.AddLine();
        text.Kept.Should().BeGreaterThanOrEqualTo(40_000);

        text.Begin("a".AsMemory(), RegistryOf(("Latin", "a")), (PdfFamilyTextFont)Latin.Font, Latin, drawsBoxes: true);

        text.Kept.Should().Be(0);
        text.AddLine();

        // What a short text took is there for the next.
        text.Begin("a".AsMemory(), RegistryOf(("Latin", "a")), (PdfFamilyTextFont)Latin.Font, Latin, drawsBoxes: true);

        text.Kept.Should().BeGreaterThan(0);
    }

    [Fact]
    public void Spacing_among_several_accents_is_refused_before_anything_is_written() =>
        Draw(RegistryOf(("Latin", "a\u0327\u0316\u0317")), page =>
        {
            // Each fits a number of a file; the three between four glyphs do not.
            var style = Latin with { CharacterSpacing = ContentNumber.Largest / 2 / 1e6, Size = (PdfLength)0.001 };
            FluentActions.Invoking(() => page.DrawText("a\u0327\u0316\u0317", 0, 0, style)).Should().Throw<ArgumentException>().WithMessage("The text reaches farther*");
            page.DrawText("a", 0, 0, Latin);
        }).Shown.Should().ContainSingle();

    [Fact]
    public void A_font_a_line_break_alone_is_of_is_not_opened()
    {
        var path = Path.Combine(Path.GetTempPath(), $"adcodicem-{Guid.NewGuid():N}.ttf");
        File.WriteAllBytes(path, FaceFile.Of("Spaces", " ").ToArray());
        var registry = new PdfFontRegistry(options => options.AddFont(FaceFile.Of("Latin", "a").ToArray()).AddFont(path));
        _ = registry.Measure("a ", Latin);
        File.Delete(path);

        Draw(registry, page => page.DrawText("a\na", new PdfRectangle(0, 0, 100, 700), Latin)).Shown.Should().HaveCount(2);
    }

    [Theory]
    [InlineData(255, 1)]
    [InlineData(256, 0)]
    public void A_sign_goes_with_the_letters_after_it_as_far_as_it_looks_and_those_beside_it_with_it(int between, int other)
    {
        // The first font has the sign, and the second the sign and the letter.
        var registry = RegistryOf(("Signs", "→"), ("Letters", "→א"));

        var runs = registry.Resolve(new string('→', between + 1) + "א", LatinFont);

        runs[0].Face.Should().BeSameAs(registry.Faces[other]);
        runs[0].Range.End.Value.Should().BeGreaterThan(between);
    }

    [Fact]
    public void A_font_is_asked_for_its_widths_before_the_page_is_written_and_not_for_the_outline_of_a_letter_alone()
    {
        // Its table of advances is short of one, and the letter is cut within its header.
        var font = FontFile.Font(false, FontFile.Simple(0, 0, 400, 100), new byte[4], FontFile.Simple(0, 0, 400, 100))
            .With("head", FontFile.Head(1000))
            .With("hhea", FontFile.Hhea(3))
            .With("hmtx", FontFile.Words(500, 0, 501, 0))
            .With("name", FontFile.Name((3, 1, 0x409, 1, "Latin")))
            .With("cmap", FontFile.Cmap((3, 10, FaceFile.Characters("ab"))));

        var (_, report) = GeneratedText.Generate(
            document =>
            {
                var page = document.AddPage(PdfPageSize.A4);
                page.Content.BeginText();
                FluentActions.Invoking(() => page.DrawText("a", 0, 0, Latin)).Should().Throw<InvalidOperationException>();
                page.Content.EndText();
            },
            fonts: new PdfFontRegistry(options => options.AddFont(font.ToArray())));

        report.Diagnostics.Select(said => said.Diagnostic.Code).Should().Equal(PdfDiagnosticCode.FontProgramTableTruncated);
    }

    [Fact]
    public void Word_spacing_a_registered_font_could_not_have_is_drawn_where_none_is_needed() =>
        GeneratedText.Generate(
            document => document.AddPage(PdfPageSize.A4).DrawText("a", 0, 0, GeneratedText.Helvetica with { WordSpacing = 1e36, Size = (PdfLength)0.001 }),
            fonts: RegistryOf(("Other", "в"))).Report.Diagnostics.Should().BeEmpty();

    [Fact]
    public void A_font_that_what_is_left_of_a_text_needs_is_not_opened_for_the_lines_before()
    {
        var path = Path.Combine(Path.GetTempPath(), $"adcodicem-{Guid.NewGuid():N}.ttf");
        File.WriteAllBytes(path, FaceFile.Of("Russian", "в").ToArray());
        var registry = new PdfFontRegistry(options => options.AddFont(FaceFile.Of("Latin", "a ").ToArray()).AddFont(path));
        _ = registry.Measure("aв", Latin);
        File.Delete(path);

        // A line high, too narrow for the second word: it was read to know so, and it is what remains.
        var (shown, _) = Draw(registry, page => page.DrawText("a в", new PdfRectangle(0, 0, 1.2 * Latin.Size, 1.5 * Latin.Size), Latin).Remaining.ToString().Should().Be("в"));

        shown.Should().ContainSingle();
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(200, 1)]
    [InlineData(300, 0)]
    [InlineData(-1, 0)]
    public void The_box_of_a_font_without_a_space_is_found_by_a_glyph_with_a_width_among_the_first(int wide, int found)
    {
        // The letter is the first glyph and has no width; one other has, or none.
        var count = Math.Max(wide, 1) + 2;
        var font = FontFile.Font(false, [.. Enumerable.Repeat(Array.Empty<byte>(), count)])
            .With("head", FontFile.Head(1000))
            .With("hhea", FontFile.Hhea(count))
            .With("hmtx", FontFile.Words([.. Enumerable.Range(0, count).SelectMany(glyph => (int[])[glyph == wide + 1 ? 500 : 0, 0])]))
            .With("name", FontFile.Name((3, 1, 0x409, 1, "Latin")))
            .With("cmap", FontFile.Cmap((3, 10, FaceFile.Characters("a"))));

        var (file, _) = GeneratedText.Generate(
            document => document.AddPage(PdfPageSize.A4).DrawText("Ж", 0, 700, Latin), fonts: new PdfFontRegistry(options => options.AddFont(font.ToArray())));

        var content = GeneratedText.Content(file);
        content.Count(line => line.EndsWith(" Tj", StringComparison.Ordinal)).Should().Be(found);
        content.Count(line => line.EndsWith(" re", StringComparison.Ordinal)).Should().Be(1);

        // A glyph is stretched to the box, 600 wide.
        content.Count(line => line == "120 Tz").Should().Be(found);
    }

    [Theory]
    [InlineData(500, 400, 100, 0)]
    [InlineData(0, 400, 100, 1)]
    [InlineData(500, 0, 100, 1)]
    [InlineData(500, 400, 0, 1)]
    public void A_box_is_drawn_where_the_fonts_own_shows_nothing(int advance, int width, int height, int boxes)
    {
        var font = FontFile.Font(false, FontFile.Simple(0, 0, width, height), FontFile.Simple(0, 0, 400, 100))
            .With("head", FontFile.Head(1000))
            .With("hhea", FontFile.Hhea(2))
            .With("hmtx", FontFile.Words(advance, 0, 500, 0))
            .With("name", FontFile.Name((3, 1, 0x409, 1, "Latin")))
            .With("cmap", FontFile.Cmap((3, 10, FaceFile.Characters("a"))));

        var (file, _) = GeneratedText.Generate(
            document => document.AddPage(PdfPageSize.A4).DrawText("Ж", 0, 700, Latin), fonts: new PdfFontRegistry(options => options.AddFont(font.ToArray())));

        GeneratedText.Content(file).Count(line => line.EndsWith(" re", StringComparison.Ordinal)).Should().Be(boxes);
    }

    [Fact]
    public void A_box_whose_mark_would_be_stretched_past_what_a_file_holds_has_it_as_wide_as_the_text()
    {
        var style = Latin with { HorizontalScale = ContentNumber.Largest * 0.9, Size = (PdfLength)0.001 };

        var font = FaceFile.Of("Latin", " a").With("hmtx", [.. Enumerable.Range(0, FontFile.GlyphCount).SelectMany(glyph => FontFile.Words(glyph == 1 ? 100 : 500, 0))]);

        Draw(new PdfFontRegistry(options => options.AddFont(font.ToArray())), page => page.DrawText("Ж", 0, 0, style)).Shown.Should().ContainSingle().Which.Text.Should().Be("Ж");
    }

    [Fact]
    public void A_letter_met_before_the_accent_a_font_has_only_apart_is_drawn_once()
    {
        var registry = RegistryOf(("Latin", "x\u0308\u0301"));

        Draw(registry, page => page.DrawText("x\u0344", 0, 0, Latin)).Shown.Should().ContainSingle().Which.Codes.Should().HaveCount(3);
        registry.Measure("x\u0344", Latin with { Size = (PdfLength)1000 }).Should().Be(501);
    }

    [Fact]
    public void More_accents_than_any_writing_has_are_said_to_be_missing_where_one_is() =>
        Draw(RegistryOf(("Latin", "x")), page => page.DrawText("x" + new string('\u0302', 40), 0, 0, Latin)).Report.Diagnostics.Should().ContainSingle()
            .Which.Diagnostic.Code.Should().Be(PdfDiagnosticCode.TextCodePointNotCovered);

    [Fact]
    public void A_block_in_a_standard_font_takes_its_registered_ones_along_its_lines()
    {
        var (file, _) = GeneratedText.Generate(
            document => document.AddPage(PdfPageSize.A4).DrawText("aa вг аа aa", new PdfRectangle(0, 0, 25, 700), GeneratedText.Helvetica).Remaining.Length.Should().Be(0),
            fonts: RegistryOf(("Other", "вга")));

        GeneratedText.Content(file).Count(line => line.EndsWith(" Tf", StringComparison.Ordinal)).Should().Be(5);
    }

    [Theory]
    [InlineData(PdfTextPainting.Filled, 0)]
    [InlineData(PdfTextPainting.Outlined, 1)]
    [InlineData(PdfTextPainting.Invisible, 3)]
    public void A_box_whose_font_has_no_space_is_still_extracted_and_what_follows_is_drawn_as_asked(PdfTextPainting painting, int mode)
    {
        var options = new PdfGenerationOptions { Compress = false, Target = ConformanceTarget.PdfA2u };

        var (file, _) = GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4).DrawText("aЖb", 72, 700, Latin with { Painting = painting }), options, RegistryOf(("Latin", "ab")));

        var shown = ShownText.Of(file);
        shown.Select(part => part.Text).Should().Equal("a", "Ж", "b");
        shown[2].Mode.Should().Be(mode);
        GeneratedText.Content(file).Should().Contain("3 Tr");
    }

    [Theory]
    [InlineData("a\u0301", 0, 501)]
    [InlineData("a\u0301", -501, 0)]
    [InlineData("a\u0327", 0, 501)]
    [InlineData("a\u0316", 0, 501)]
    [InlineData("a\u0338", 0, 501)]
    [InlineData("\u05D0\u05B8", 0, 501)]
    [InlineData("\u05E9\u05BC", 0, 501)]
    [InlineData("\u0628\u0650", 0, 501)]
    [InlineData("\u05E9\u05C1", 0, 0)]
    [InlineData("\u0A95\u0ABE", 0, 0)]
    [InlineData("a\u0361", 0, 0)]
    [InlineData("a\u035C", 0, 0)]
    [InlineData("a\u0315", 0, 0)]
    [InlineData("a\u031B", 0, 0)]
    public void An_accent_a_font_leaves_beside_its_letter_is_put_over_it(string text, int left, int moved)
    {
        // The letter is 0 to 400 wide of the 501 it takes, and so is its accent, which has no width.
        var shown = Marked(text, [501, 0], [0, left]);

        shown.Codes.Should().HaveCount(2);
        shown.Text.Should().Be(text);
        shown.Moves.Should().Equal(moved == 0 ? [] : [moved]);
    }

    [Theory]
    [InlineData("a\u0301", 0, 600)]
    [InlineData("a\u0301", -600, 0)]
    [InlineData("a\u20DD", 0, 600)]
    [InlineData("\u0E01\u0E34", 0, 600)]
    [InlineData("\u0E81\u0EB4", 0, 600)]
    [InlineData("a\u0345", 0, 700)]
    [InlineData("a\u0315", 0, 700)]
    [InlineData("\u3042\u3099", 0, 700)]
    [InlineData("a\u0361", 0, 350)]
    [InlineData("a\u035C", 0, 350)]
    public void An_accent_with_a_width_goes_over_its_letter_and_takes_no_room(string text, int left, int moved)
    {
        // The letter is 0 to 400 wide of the 600 it takes, and so is its accent, of the 700 it does.
        var shown = Marked(text, [600, 700, 500], [0, left, 0], "b");

        shown.Text.Should().Be(text + "b");
        shown.Moves.Should().Equal(moved is 0 or 700 ? [700] : [moved, 700 - moved]);
        shown.End.Should().BeApproximately(11, 0.0001);
        MarkedRegistry(text + "b", [600, 700, 500], [0, left, 0]).Measure(text + "b", Latin).Should().BeApproximately(11, 0.0001);
    }

    [Theory]
    [InlineData(-600, new double[] { 1400 })]
    [InlineData(-201, new double[] { 1400 })]
    [InlineData(-200, new double[] { 700, 700 })]
    [InlineData(0, new double[] { 700, 700 })]
    public void A_mark_a_font_draws_back_over_its_letter_is_not_taken_back_again(int left, double[] moves)
    {
        // The vowel of a Lao word, whose tone is of a class that has no accent of the letter centered.
        var shown = Marked("\u0E99\u0EB1\u0EC9", [600, 700, 700], [0, left, 0], "b");

        shown.Text.Should().Be("\u0E99\u0EB1\u0EC9b");
        shown.Moves.Should().Equal(moves);
    }

    [Theory]
    [InlineData("\u0A95\u0ABE")]
    [InlineData("\u0D15\u0D41")]
    [InlineData("\u0C95\u0CCD")]
    public void A_sign_the_fonts_of_its_script_draw_after_the_letter_keeps_its_place_and_its_width(string text)
    {
        var shown = Marked(text, [600, 700, 500], [0, 0, 0], "b");

        shown.Text.Should().Be(text + "b");
        shown.Moves.Should().BeEmpty();
        shown.End.Should().BeApproximately(18, 0.0001);
    }

    [Theory]
    [InlineData("\u0301", 7)]
    [InlineData("\u0345", 7)]
    [InlineData("\u0302\u0301", 7)]
    public void An_accent_with_no_letter_before_it_is_drawn_where_it_stands(string text, double end)
    {
        var shown = Marked(text, [.. text.Select(_ => 700)], [.. text.Select(_ => 0)]);

        shown.Text.Should().Be(text);
        shown.End.Should().BeApproximately(end, 0.0001);
        shown.Moves.Should().Equal(text.Length == 1 ? [] : [700]);
    }

    [Theory]
    [InlineData(0, 300)]
    [InlineData(-600, -300)]
    public void Each_accent_goes_over_the_letter_whether_or_not_the_one_before_has_a_width(int left, int moved) =>
        Marked("a\u0316\u0301", [600, 300, 0], [0, 0, left]).Moves.Should().Equal(600, moved);

    [Fact]
    public void A_space_with_an_accent_is_no_place_to_break_a_line()
    {
        var (file, _) = GeneratedText.Generate(
            document =>
            {
                document.AddPage(PdfPageSize.A4).DrawText("ab \u0301", new PdfRectangle(0, 0, 12.4, 700), GeneratedText.Helvetica with { Size = (PdfLength)10 });
            },
            fonts: RegistryOf(("Other", " \u0301")));

        GeneratedText.Content(file).Where(line => line.EndsWith(" Td", StringComparison.Ordinal)).Select(line => line.Split(' ')[1]).Distinct().Should().HaveCount(2);
    }

    [Theory]
    [InlineData('\u200D')]
    [InlineData('\uFE0F')]
    public void A_line_breaks_at_a_space_with_what_shows_nothing_after_it(char silent)
    {
        var text = $"aa {silent}aa";
        var style = Latin with { Size = (PdfLength)10 };

        var (file, _) = GeneratedText.Generate(
            document =>
            {
                var page = document.AddPage(PdfPageSize.A4);
                page.DrawText(text, new PdfRectangle(0, 0, 17, 700), style);
                page.DrawText(text, new PdfRectangle(0, 0, 17, 300), GeneratedText.Helvetica with { Size = (PdfLength)10 });
            },
            fonts: RegistryOf(("Latin", "a ")));

        GeneratedText.Content(file).Count(line => line.EndsWith(" Tj", StringComparison.Ordinal) || line.EndsWith(" TJ", StringComparison.Ordinal)).Should().Be(4);
    }

    /// <summary>Draws a text, and what follows it, in a font whose glyphs are 400 wide and stand where they are told.</summary>
    private static ShownText Marked(string text, int[] advances, int[] lefts, string after = "")
    {
        var (file, _) = GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4).DrawText(text + after, 0, 700, Latin), fonts: MarkedRegistry(text + after, advances, lefts));
        return ShownText.Of(file).Should().ContainSingle().Subject;
    }

    private static PdfFontRegistry MarkedRegistry(string text, int[] advances, int[] lefts)
    {
        var font = FontFile.Font(false, [FontFile.Simple(0, 0, 400, 100), .. lefts.Select(left => FontFile.Simple(left, 0, left + 400, 100))])
            .With("head", FontFile.Head(1000))
            .With("hhea", FontFile.Hhea(advances.Length + 1))
            .With("hmtx", FontFile.Words([500, 0, .. advances.SelectMany((advance, i) => (int[])[advance, lefts[i]])]))
            .With("name", FontFile.Name((3, 1, 0x409, 1, "Latin")))
            .With("cmap", FontFile.Cmap((3, 10, FaceFile.Characters(text))));
        return new PdfFontRegistry(options => options.AddFont(font.ToArray()));
    }

    [Fact]
    public void A_font_that_can_no_longer_be_read_is_refused_and_the_page_goes_on()
    {
        var path = Path.Combine(Path.GetTempPath(), $"adcodicem-{Guid.NewGuid():N}.ttf");
        File.WriteAllBytes(path, FaceFile.Of("Russian", "в").ToArray());
        var registry = new PdfFontRegistry(options => options.AddFont(FaceFile.Of("Latin", "a").ToArray()).AddFont(path));
        _ = registry.Measure("aв", Latin);
        File.Delete(path);

        var (shown, _) = Draw(registry, page =>
        {
            FluentActions.Invoking(() => page.DrawText("aв", 72, 700, Latin)).Should().Throw<IOException>();
            FluentActions.Invoking(() => page.DrawText("aв", 72, 700, GeneratedText.Helvetica)).Should().Throw<IOException>();
            page.DrawText("a", 72, 600, Latin);
        });

        shown.Should().ContainSingle().Which.Y.Should().Be(600);
    }

    [Fact]
    public void A_font_whose_outlines_do_not_read_is_left_out_for_one_whose_do()
    {
        var broken = FaceFile.Of("Broken", "в").Without("glyf").Without("loca").With("CFF ", new byte[40]);
        var registry = new PdfFontRegistry(options => options
            .AddFont(FaceFile.Of("Latin", "a").ToArray())
            .AddFont(FaceFile.Collection(broken, FaceFile.Of("Sound", "в"))));

        registry.Resolve("в", LatinFont)[0].Face.Family.Should().Be((PdfFontFamily)"Sound");
        var empty = FaceFile.Of("Empty", "в").With("maxp", FontFile.Words(0, 0x5000, 0));
        FluentActions.Invoking(() => new PdfFontRegistry(options => options.AddFont(empty.ToArray()))).Should().Throw<PdfFontFormatException>();
    }

    [Fact]
    public void The_place_of_what_follows_many_wide_signs_is_right()
    {
        var wide = FontFile.Font(false, [], [], [])
            .With("head", FontFile.Head(16))
            .With("hhea", FontFile.Hhea(3))
            .With("hmtx", FontFile.Words(16, 0, 16, 0, 65535, 0))
            .With("name", FontFile.Name((3, 1, 0x409, 1, "Latin")))
            .With("cmap", FontFile.Cmap((3, 10, FaceFile.Characters("a\u0903"))));
        var registry = new PdfFontRegistry(options => options.AddFont(wide.ToArray()));

        registry.Measure("a" + new string('\u0903', 600), Latin with { Size = (PdfLength)1 }).Should().BeGreaterThan(600 * 4095d);
    }

    /// <summary>A long text, in the timing collection: a test beside it would count in its time.</summary>
    [Collection(TimingCollection.Name)]
    public sealed class Continued
    {
        [Fact]
        public void A_text_of_signs_alone_drawn_on_over_many_cells_is_not_read_to_its_end_for_each()
        {
            var registry = RegistryOf(("Latin", "a 1"), ("Signs", "☑"));
            var rest = string.Concat(Enumerable.Repeat("☑ 1 ", 1_000_000)).AsMemory();
            var document = new PdfGenerator(new PdfGenerationOptions(), registry).Begin(new MemoryStream());
            var page = document.AddPage(PdfPageSize.A4);
            var started = ThreadCpuTime.Used;

            for (var cell = 0; cell < 1_000; cell++)
            {
                rest = page.DrawText(rest, new PdfRectangle(0, 0, 50, 15), Latin).Remaining;
            }

            (ThreadCpuTime.Used - started).Should().BeLessThan(TimeSpan.FromSeconds(5), "read to its end at each cell, it would take four billion characters");
        }
    }

    [Fact]
    public void A_line_ends_where_the_text_says_even_in_a_font_without_a_space()
    {
        var options = new PdfGenerationOptions { Compress = false, MissingCharacters = PdfMissingCharacterPolicy.Refuse };

        var (file, _) = GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4).DrawText("a\nb", new PdfRectangle(0, 0, 200, 700), Latin), options, RegistryOf(("Latin", "ab")));

        ShownText.Of(file).Select(part => part.Text).Should().Equal("a", "b");
    }

    [Fact]
    public void Spacing_too_large_for_the_size_is_refused_before_anything_is_written() =>
        Draw(RegistryOf(("Latin", "a\u0327")), page =>
        {
            FluentActions.Invoking(() => page.DrawText("a\u0327", 0, 0, Latin with { CharacterSpacing = 1e36, Size = (PdfLength)0.001 })).Should().Throw<ArgumentException>().WithMessage("The text reaches farther*");
            page.DrawText("a", 0, 0, Latin);
        }).Shown.Should().ContainSingle();

    [Fact]
    public void Characters_that_show_nothing_are_not_said_to_be_missing() =>
        Draw(Noto.Value, page => page.DrawText("a\u0E01\u00ADb", 0, 0, Style("Noto Sans"))).Report.Diagnostics.Should().ContainSingle()
            .Which.Diagnostic.Message.Should().Contain("no glyph for U+0E01:");

    [Fact]
    public void A_letter_taken_apart_comes_from_the_font_of_its_script_first()
    {
        var registry = new PdfFontRegistry(options => options
            .AddFont(FaceFile.Of("First", "e\u0302\u0301").ToArray())
            .AddFont(FaceFile.Of("Chosen", "e\u0302\u0301").ToArray())
            .AddFont(FaceFile.Of("Latin", "a").ToArray())
            .UseForScript(PdfScript.Latin, (PdfFontFamily)"Chosen"));

        registry.Resolve("ế", LatinFont)[0].Face.Family.Should().Be((PdfFontFamily)"Chosen");
    }

    [Fact]
    public void A_syllable_of_Korean_whose_letters_are_drawn_apart_is_said() =>
        Draw(RegistryOf(("Latin", "\u1112\u119E\u11AB")), page => page.DrawText("\u1112\u119E\u11AB", 0, 0, Latin)).Report.Diagnostics.Should().ContainSingle()
            .Which.Diagnostic.Message.Should().Contain(" Hang,");

    [Fact]
    public void The_lines_of_a_block_stand_by_the_first_font_whatever_draws_them()
    {
        var tall = FaceFile.Of("Russian", "в").With("hhea", FontFile.Hhea(FontFile.GlyphCount, 3000, -1000));
        var registry = new PdfFontRegistry(options => options.AddFont(FaceFile.Of("Latin", "a").ToArray()).AddFont(tall.ToArray()));

        var (shown, _) = Draw(registry, page =>
        {
            page.DrawText("a", new PdfRectangle(0, 0, 100, 700), Latin);
            page.DrawText("в", new PdfRectangle(0, 0, 100, 700), Latin);
        });

        shown[1].Y.Should().Be(shown[0].Y);
    }

    [Fact]
    public void Text_of_characters_that_show_nothing_draws_nothing()
    {
        GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4).DrawText("\u200B\u00AD", 0, 0, Latin), fonts: RegistryOf(("Latin", "a"))).Report.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void Standard_and_registered_fonts_are_drawn_on_one_page()
    {
        var (file, _) = GeneratedText.Generate(
            document =>
            {
                var page = document.AddPage(PdfPageSize.A4);
                page.DrawText("a", 0, 700, Latin);
                page.DrawText("b", 0, 600, GeneratedText.Helvetica);
                page.DrawText("a", 0, 500, Latin);
            },
            fonts: RegistryOf(("Latin", "a")));

        GeneratedText.Content(file).Count(line => line.EndsWith(" Tf", StringComparison.Ordinal)).Should().Be(3);
    }

    [Fact]
    public void Two_orders_of_the_fonts_that_resolve_alike_give_the_same_bytes()
    {
        Written(("Latin", "ab "), ("Russian", "вг"), ("Greek", "α")).Should().Equal(Written(("Greek", "α"), ("Russian", "вг"), ("Latin", "ab ")));

        static byte[] Written(params (string Family, string Characters)[] fonts) =>
            GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4).DrawText("ab вг α", 72, 700, Latin), PdfGenerationOptions.Default, RegistryOf(fonts)).File;
    }

    [Fact]
    public void A_registry_that_is_not_the_librarys_is_refused_and_none_is_an_empty_one()
    {
        var other = Substitute.For<IPdfFontRegistry>();

        FluentActions.Invoking(() => new PdfGenerator(PdfGenerationOptions.Default, other)).Should().Throw<ArgumentException>().WithParameterName("fonts");
        FluentActions.Invoking(() => new PdfGenerator(options => options.Compress(), other)).Should().Throw<ArgumentException>().WithParameterName("fonts");
    }

    [Fact]
    public void Every_character_is_shown_in_its_order_by_a_font_that_has_it_or_said_to_be_missing()
    {
        // Letters of several scripts, accents, spaces, what shows nothing, halves of pairs and characters past the first plane.
        string[] parts = ["a", "é", "e\u0301", "Ж", "π", "漢", "\U0001D49C", "\u202F", "\u00AD", "\u200D", "ế", "ﬁ", "\uD800", "각", "\u0378", " ", "1", "«", "\uE000", "\U00020BB7"];
        var texts = Gen.Elements(parts).ArrayOf().Where(drawn => drawn.Length > 0).Select(string.Concat).ToArbitrary();

        Prop.ForAll(texts, text =>
        {
            var (file, report) = GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4).DrawText(text, 72, 700, Style("Noto Sans")), fonts: Noto.Value);
            var visible = text.Any(character => !UnicodeText.IsIgnorable(character));
            var shown = visible ? ShownText.Of(file) : [];
            var missing = Noto.Value.Resolve(text, PdfTextFont.OfFamily((PdfFontFamily)"Noto Sans")).Any(run => run.IsMissing);

            // What shows nothing before the first glyph has none to go with.
            var expected = visible ? text.TrimStart('\u00AD', '\u200D').Replace('\uD800', '\uFFFD') : "";
            string.Concat(shown.Select(part => part.Text)).Should().Be(expected);
            report.Diagnostics.Any(said => said.Diagnostic.Code == PdfDiagnosticCode.TextCodePointNotCovered).Should().Be(missing);
        }).QuickCheckThrowOnFailure();
    }

    private static PdfTextStyle Style(string family) => PdfTextStyle.CreateBuilder().InFamily((PdfFontFamily)family).OfSize(10).Build();

    private static (List<ShownText> Shown, PdfOperationReport Report) Draw(PdfFontRegistry registry, Action<IPdfPageWriter> draw)
    {
        var (file, report) = GeneratedText.Generate(document => draw(document.AddPage(PdfPageSize.A4)), fonts: registry);
        return (ShownText.Of(file), report);
    }

    internal static PdfFontRegistry RegistryOf(params (string Family, string Characters)[] fonts) =>
        new(options => _ = fonts.Aggregate(options, (builder, font) => builder.AddFont(FaceFile.Of(font.Family, font.Characters).ToArray())));
}
