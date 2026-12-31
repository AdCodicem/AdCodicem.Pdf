using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Fonts.Standard;
using AdCodicem.Pdf.Tests.Fonts;
using AdCodicem.Pdf.Unicode;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary>Text drawn by the core's own path: the operators written, the lines a rectangle takes, and what no font has.</summary>
public class SimpleTextTests
{
    private static readonly PdfTextStyle Helvetica = GeneratedText.Helvetica;

    [Fact]
    public void A_line_of_text_is_drawn_where_it_is_asked()
    {
        GeneratedText.Content(page => page.DrawText("Été", 72, 700.5, Helvetica))
            .Should().Equal("q", "/F1 10 Tf", "BT", "72 700.5 Td", "(\u00C9t\u00E9) Tj", "ET", "Q");
    }

    [Fact]
    public void A_style_sets_what_it_says_and_nothing_more()
    {
        GeneratedText.Content(page => page.DrawText("a", 0, 0, style => style
                .UseStandardFont(PdfStandardFont.Helvetica).OfSize(9).Colored(new PdfRgbColor(1, 0, 0)).SpaceCharactersBy(0.5).SpaceWordsBy(-1).ScaleHorizontallyTo(80)))
            .Should().Equal("q", "1 0 0 rg", "/F1 9 Tf", "0.5 Tc", "-1 Tw", "80 Tz", "BT", "0 0 Td", "(a) Tj", "ET", "Q");
        GeneratedText.Content(page => page.DrawText("a", 0, 0, Helvetica with { Painting = PdfTextPainting.Outlined, Size = (PdfLength)30 }))
            .Should().Equal("q", "0 G", "1 w", "/F1 30 Tf", "1 Tr", "BT", "0 0 Td", "(a) Tj", "ET", "Q");
        GeneratedText.Content(page => page.DrawText("a", 0, 0, Helvetica with { Painting = PdfTextPainting.Invisible, Color = new PdfGrayColor(0.5) }))
            .Should().Equal("q", "/F1 10 Tf", "3 Tr", "BT", "0 0 Td", "(a) Tj", "ET", "Q");
        GeneratedText.Content(page => page.DrawText("a", 0, 0, Helvetica with { Language = (PdfLanguage)"fr" }))
            .Should().Equal("q", "/Span <</Lang (fr)>> BDC", "/F1 10 Tf", "BT", "0 0 Td", "(a) Tj", "ET", "EMC", "Q");
    }

    [Fact]
    public void Text_drawn_between_two_calls_of_the_caller_s_undoes_the_text_settings_they_left()
    {
        GeneratedText.Content(page =>
            {
                page.Content.SetTextRise(5).SetCharacterSpacing(3);
                page.DrawText("a", 0, 0, Helvetica with { Painting = PdfTextPainting.Outlined });
            })
            .Should().Equal("5 Ts", "3 Tc", "q", "0 G", "0.3333 w", "[]0 d", "/F1 10 Tf", "0 Tc", "0 Tw", "100 Tz", "1 Tr", "0 Ts", "BT", "0 0 Td", "(a) Tj", "ET", "Q");
    }

    [Fact]
    public void Text_drawn_after_another_painting_of_the_caller_s_is_filled()
    {
        GeneratedText.Content(page =>
            {
                page.Content.SetTextRenderingMode(PdfTextRenderingMode.Invisible);
                page.DrawText("a", 0, 0, Helvetica);
            })
            .Should().Equal("3 Tr", "q", "0 g", "/F1 10 Tf", "0 Tc", "0 Tw", "100 Tz", "0 Tr", "0 Ts", "BT", "0 0 Td", "(a) Tj", "ET", "Q");
    }

    [Fact]
    public void Text_is_not_drawn_in_a_path_or_a_text_object_of_the_caller_s()
    {
        GeneratedText.Generate(document =>
        {
            var page = document.AddPage(PdfPageSize.A4);
            page.Content.BeginText();
            FluentActions.Invoking(() => page.DrawText("a", 0, 0, Helvetica)).Should().Throw<InvalidOperationException>();
            page.Content.EndText();
        });
    }

    [Theory]
    [InlineData("a\tb\r\nc\u2028d", "a b c d")]
    [InlineData("so\u00ADft", "soft")]
    [InlineData("a\u200Bb\uFEFF", "ab")]
    [InlineData("e\u0301t", "\u00E9t")]
    [InlineData("a\uFE0Fb", "ab")]
    [InlineData("\u200D\uFE0Fa", "a")]
    [InlineData("\u2022 \u20AC", "\u0095 \u0080")]
    public void Characters_with_no_glyph_of_their_own_are_drawn_as_what_they_show(string text, string drawn)
    {
        GeneratedText.Content(page => page.DrawText(text, 0, 0, Helvetica)).Should().Contain($"({drawn}) Tj");
    }

    [Fact]
    public void A_space_the_font_lacks_is_as_wide_as_it_asks_and_says_what_it_is()
    {
        // The narrow no-break space French sets before a colon: 200 where the space is 278.
        GeneratedText.Content(page => page.DrawText("a\u202F:", 0, 0, Helvetica))
            .Should().Equal("q", "/F1 10 Tf", "BT", "0 0 Td", "(a) Tj", "/Span <</ActualText <FEFF202F>>> BDC", "[( ) 78] TJ", "EMC", "(:) Tj", "ET", "Q");
    }

    [Theory]
    [InlineData('\u00A0', 278, "Helvetica")]
    [InlineData('\u1680', 278, "Helvetica")]
    [InlineData('\u2000', 500, "Helvetica")]
    [InlineData('\u2001', 1000, "Helvetica")]
    [InlineData('\u2002', 500, "Helvetica")]
    [InlineData('\u2003', 1000, "Helvetica")]
    [InlineData('\u2004', 1000 / 3d, "Helvetica")]
    [InlineData('\u2005', 250, "Helvetica")]
    [InlineData('\u2006', 1000 / 6d, "Helvetica")]
    [InlineData('\u2007', 556, "Helvetica")]
    [InlineData('\u2008', 278, "Helvetica")]
    [InlineData('\u2009', 200, "Helvetica")]
    [InlineData('\u200A', 100, "Helvetica")]
    [InlineData('\u202F', 200, "Helvetica")]
    [InlineData('\u205F', 4000 / 18d, "Helvetica")]
    [InlineData('\u3000', 1000, "Helvetica")]
    [InlineData('\u00A0', 250, "Symbol")]
    public void Each_white_space_has_its_width(char space, double width, string font)
    {
        var text = new StandardText();
        text.Begin(space.ToString().AsMemory(), new StandardFontResource(StandardFontMetrics.Find(font)!), null, PdfTextStyle.Default with { Size = (PdfLength)1000 });

        text.AddLine();

        text.LineWidth(0).Should().BeApproximately(width, 1e-9);
    }

    [Theory]
    [InlineData("Helvetica")]
    [InlineData("Times-Bold")]
    [InlineData("Courier")]
    public void A_line_is_as_wide_as_the_sum_of_its_characters(string font)
    {
        var metrics = StandardFontMetrics.Find(font)!;
        var style = PdfTextStyle.Default with { Size = (PdfLength)7, CharacterSpacing = 0.25, WordSpacing = 1.5, HorizontalScale = 90 };
        const string Line = "Pièce n° 2 — « Été »";
        var text = new StandardText();
        text.Begin(Line.AsMemory(), new StandardFontResource(metrics), null, style);

        text.AddLine();

        var sum = Line.Sum(character => metrics.Encoding.TryEncode(character, out var code) ? metrics.WidthOf(code, metrics.Encoding) : throw new InvalidOperationException());
        text.LineWidth(0).Should().BeApproximately(((sum * 7 / 1000d) + ((Line.Length - 1) * 0.25) + (Line.Count(character => character == ' ') * 1.5)) * 0.9, 1e-9);
    }

    [Fact]
    public void A_block_breaks_its_lines_at_spaces_and_gives_what_is_left()
    {
        // A lowercase a, a b and a space are 556, 556 and 278 wide: "aaa " is 19.46 points.
        PdfTextFit? fit = null;

        var content = GeneratedText.Content(page => fit = page.DrawText("aaa bbb  aaa bbb", new PdfRectangle(100, 0, 120, 24), Helvetica));

        content.Where(line => line.EndsWith("Tj", StringComparison.Ordinal)).Should().Equal("(aaa ) Tj", "(bbb  ) Tj");
        content.Where(line => line.EndsWith("Td", StringComparison.Ordinal)).Should().Equal("100 15.445 Td", "100 3.445 Td");
        Of(fit!).Should().Be((24, "aaa bbb"));
        fit!.IsComplete.Should().BeFalse();
    }

    [Theory]
    [InlineData("a\nb", 100, "a", "b")]
    [InlineData("a\r\nb\rc\n", 100, "a", "b", "c")]
    [InlineData("a\n\nb", 100, "a", "b")]
    [InlineData("aaaaaaa", 20, "aaa", "aaa", "a")]
    [InlineData("a aaaaa", 20, "a ", "aaa", "aa")]
    [InlineData("aa", 1, "a", "a")]
    [InlineData("a\u00A0a a", 15, "a\u00A0a ", "a")]
    [InlineData("aa\u200Baa", 20, "aa", "aa")]
    [InlineData("aaa   ", 17, "aaa   ")]
    public void A_line_ends_at_a_break_a_space_or_within_a_word_too_wide(string text, double width, params string[] lines)
    {
        PdfTextFit? fit = null;

        GeneratedText.Content(page => fit = page.DrawText(text, new PdfRectangle(0, 0, width, 800), Helvetica))
            .Where(line => line.EndsWith("Tj", StringComparison.Ordinal)).Should().Equal(lines.Select(line => $"({line}) Tj"));

        fit!.IsComplete.Should().BeTrue();
        fit.Height.Should().BeApproximately(12 * (text.Contains("\n\n", StringComparison.Ordinal) ? lines.Length + 1 : lines.Length), 1e-9);
    }

    [Fact]
    public void Lines_stand_left_centered_or_right_without_the_spaces_they_end_with()
    {
        Starts(_ => { }).Should().Equal("0", "0");
        Starts(block => block.AlignCenter()).Should().Equal("4.44", "4.44");
        Starts(block => block.AlignRight()).Should().Equal("8.88", "8.88");
        Starts(block => block.AlignRight().SpaceLinesBy(2)).Should().Equal("8.88", "8.88");

        static IEnumerable<string> Starts(Action<PdfTextBlockOptionsBuilder> block) =>
            GeneratedText.Content(page => page.DrawText("aa aa", new PdfRectangle(0, 0, 20, 100), Helvetica, block).IsComplete.Should().BeTrue())
                .Where(line => line.EndsWith("Td", StringComparison.Ordinal)).Select(line => line.Split(' ')[0]);
    }

    [Fact]
    public void A_rectangle_lower_than_a_line_takes_none()
    {
        GeneratedText.Generate(document =>
        {
            var page = document.AddPage(PdfPageSize.A4);
            Of(page.DrawText("a b", new PdfRectangle(0, 0, 100, 11.9), Helvetica)).Should().Be((0, "a b"));
            Of(page.DrawText("", new PdfRectangle(0, 0, 100, 100), Helvetica)).Should().Be((0, ""));
            Of(page.DrawText("a", new PdfRectangle(0, 0, 100, 100), style => style.UseStandardFont(PdfStandardFont.Helvetica).OfSize(10))).Should().Be((12, ""));
            Of(page.DrawText("a", new PdfRectangle(0, 0, 100, 100), style => style.UseStandardFont(PdfStandardFont.Helvetica).OfSize(10), block => block.SpaceLinesBy(2))).Should().Be((20, ""));
        });
    }

    [Fact]
    public void A_character_the_font_lacks_is_a_box_that_says_what_it_is()
    {
        var (file, report) = GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4).DrawText("a\u4E2Db\U0001F600", 0, 0, Helvetica));

        GeneratedText.Content(file).Should().Equal(
            "q", "0 G", "0.3333 w", "/F1 10 Tf",
            "BT", "0 0 Td", "(a) Tj", "ET",
            "/Span <</ActualText <FEFF4E2D>>> BDC", "6.31 0 4.5 6.6 re", "S", "BT", "215.8273 Tz", "5.56 0 Td", "( ) Tj", "100 Tz", "ET", "EMC",
            "BT", "11.56 0 Td", "(b) Tj", "ET",
            "/Span <</ActualText <FEFFD83DDE00>>> BDC", "17.87 0 4.5 6.6 re", "S", "BT", "215.8273 Tz", "17.12 0 Td", "( ) Tj", "100 Tz", "ET", "EMC",
            "Q");
        var diagnostic = report.Diagnostics.Should().ContainSingle().Which.Diagnostic;
        diagnostic.Code.Should().Be(PdfDiagnosticCode.TextCodePointNotCovered);
        diagnostic.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        diagnostic.Message.Should().Be("The font Helvetica has no glyph for U+4E2D, U+1F600: a box is drawn in place of each.");
    }

    [Fact]
    public void A_missing_character_of_an_invisible_text_is_said_and_not_painted()
    {
        GeneratedText.Content(page => page.DrawText("\u4E2D", 0, 0, Helvetica with { Painting = PdfTextPainting.Invisible }))
            .Should().Equal("q", "/F1 10 Tf", "3 Tr", "/Span <</ActualText <FEFF4E2D>>> BDC", "BT", "215.8273 Tz", "0 0 Td", "( ) Tj", "100 Tz", "ET", "EMC", "Q");
    }

    [Theory]
    [InlineData("x\u0301")]
    [InlineData("a\u0301\u0301\u0301\u0301\u0301\u0301\u0301\u0301\u0301")]
    [InlineData("\u0007")]
    public void Characters_seen_as_one_are_missing_together(string text)
    {
        var (file, report) = GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4).DrawText(text, 0, 0, Helvetica));

        GeneratedText.Content(file).Count(line => line.StartsWith("/Span", StringComparison.Ordinal)).Should().Be(1);
        report.Diagnostics.Should().ContainSingle();
    }

    [Fact]
    public void Half_of_a_surrogate_pair_is_a_box_that_stands_for_no_character()
    {
        var (file, report) = GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4).DrawText("a\uD800", 0, 0, Helvetica));

        GeneratedText.Content(file).Should().Contain("/Span <</ActualText <FEFFFFFD>>> BDC");
        report.Diagnostics.Should().ContainSingle().Which.Diagnostic.Message.Should().Contain("U+D800");
    }

    [Fact]
    public void The_missing_characters_are_counted_and_listed_up_to_a_bound()
    {
        var many = string.Concat(Enumerable.Range(0, 70).Select(i => (char)(0x4E00 + i))) + "\u4E00\u4E00";

        var message = GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4).DrawText(many, 0, 0, Helvetica)).Report.Diagnostics.Should().ContainSingle().Which.Diagnostic.Message;

        message.Should().Contain("U+4E00 (3 times), U+4E01,").And.Contain("U+4E3F and 6 more:").And.NotContain("U+4E40");
    }

    [Fact]
    public void Characters_a_block_left_over_are_not_missing()
    {
        GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4).DrawText("a \u4E2D", new PdfRectangle(0, 0, 10, 12), Helvetica).Remaining.ToString().Should().Be("\u4E2D"))
            .Report.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void Missing_characters_refused_leave_the_page_as_it_was()
    {
        var (file, report) = GeneratedText.Generate(
            document =>
            {
                var page = document.AddPage(PdfPageSize.A4);
                FluentActions.Invoking(() => page.DrawText("a\u4E2D\u4E2D", 0, 0, Helvetica)).Should().Throw<ArgumentException>().WithParameterName("text")
                    .WithMessage("Neither the font Helvetica nor one registered has a glyph for U+4E2D (2 times), and the options refuse a missing character.*");
                page.DrawText("b", 0, 0, Helvetica);
            },
            new PdfGenerationOptions { Compress = false, MissingCharacters = PdfMissingCharacterPolicy.Refuse });

        GeneratedText.Content(file).Should().Equal("q", "/F1 10 Tf", "BT", "0 0 Td", "(b) Tj", "ET", "Q");
        report.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_style_that_names_families_is_drawn_with_the_librarys_own_font_where_none_is_registered() =>
        ShownText.Of(GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4).DrawText("a", 0, 0, PdfTextStyle.Default)).File)
            .Should().ContainSingle().Which.Font.Should().StartWith("Liberation");

    [Fact]
    public void Text_that_reaches_past_any_page_is_refused_whole()
    {
        GeneratedText.Content(page =>
        {
            FluentActions.Invoking(() => page.DrawText("aa", 3.4e38, 0, Helvetica with { Size = (PdfLength)1e9, HorizontalScale = 1e30 })).Should().Throw<ArgumentException>().WithMessage("The text reaches farther*");
            FluentActions.Invoking(() => page.DrawText("a\nb", new PdfRectangle(0, 0, 1e10, 3.4e38), Helvetica with { Size = (PdfLength)1e9 }, PdfTextBlockOptions.Default with { LineSpacing = 1e28 })).Should().Throw<ArgumentException>().WithMessage("The text reaches farther*");
            FluentActions.Invoking(() => page.DrawText("a", 0, 0, Helvetica with { HorizontalScale = 3e38, Size = (PdfLength)1e-3 })).Should().Throw<ArgumentException>().WithMessage("The text reaches farther*");
        }).Should().BeEmpty();
    }

    [Fact]
    public void A_line_longer_than_the_buffer_is_shown_in_several_strings()
    {
        GeneratedText.Content(page => page.DrawText(new string('a', 2050), 0, 0, Helvetica))
            .Where(line => line.EndsWith("Tj", StringComparison.Ordinal)).Select(line => line.Length - 5).Should().Equal(1024, 1024, 2);
    }

    [Fact]
    public void The_room_added_after_a_character_is_not_part_of_a_line_s_width()
    {
        // The seven letters of INVOICE are 49.344 points wide at 12, and six gaps of 6 lie between them.
        var tracked = Helvetica with { Size = (PdfLength)12, CharacterSpacing = 6 };
        const double Width = 49.344 + 36;

        Start(new PdfRectangle(100, 0, 300, 20), PdfTextAlignment.Right).Should().BeApproximately(300 - Width, 0.001);
        Start(new PdfRectangle(100, 0, 300, 20), PdfTextAlignment.Center).Should().BeApproximately(200 - (Width / 2), 0.001);

        GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4).DrawText("INVOICE\u200B", new PdfRectangle(0, 0, Width + 0.01, 100), tracked).Height.Should().BeApproximately(14.4, 0.001));

        double Start(PdfRectangle area, PdfTextAlignment alignment) => double.Parse(
            GeneratedText.Content(page => page.DrawText("INVOICE", area, tracked, new PdfTextBlockOptions { Alignment = alignment })).Single(line => line.EndsWith("Td", StringComparison.Ordinal)).Split(' ')[0],
            System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public void A_character_is_drawn_as_the_one_it_is_equal_to()
    {
        // The angstrom sign is the letter A with a ring, to Unicode.
        GeneratedText.Content(page => page.DrawText("\u212B", 0, 0, Helvetica)).Should().Equal(GeneratedText.Content(page => page.DrawText("\u00C5", 0, 0, Helvetica)));
    }

    [Fact]
    public void What_a_letter_and_its_mark_make_is_what_unicode_says_they_do()
    {
        var others = new List<string>();
        var encodings = new[] { SimpleEncoding.WinAnsi, SimpleEncoding.Symbol, SimpleEncoding.Dingbats };
        const string Marks = "\u0300\u0301\u0302\u0303\u0304\u0306\u0307\u0308\u030A\u030B\u030C\u0327\u0328\u0338\u0340\u0341";

        for (var first = 0x20; first < 0xFFFE; first++)
        {
            var character = (char)first;

            if (char.IsSurrogate(character) || character is >= '\uFDD0' and <= '\uFDEF')
            {
                continue;
            }

            Holds(character.ToString(), Composed(character.ToString()));

            foreach (var mark in Marks)
            {
                Holds($"{character}{mark}", Composed($"{character}{mark}"));
            }
        }

        others.Should().BeEmpty();

        static char? Composed(string text)
        {
            var composed = new int[UnicodeComposition.Room];
            return UnicodeComposition.Compose(text, composed) == 1 ? (char)composed[0] : null;
        }

        // Unicode's answer is one character an encoding has where ours is, and the same.
        void Holds(string text, char? ours)
        {
            var theirs = text.Normalize(System.Text.NormalizationForm.FormC);

            foreach (var encoding in encodings)
            {
                if (text.Length == 1 && encoding.TryEncode(text[0], out _))
                {
                    continue;
                }

                var expected = theirs.Length == 1 && encoding.TryEncode(theirs[0], out var code) ? code : (byte?)null;
                var actual = ours is { } character && encoding.TryEncode(character, out var written) ? written : (byte?)null;

                if (expected != actual)
                {
                    others.Add($"{string.Join(' ', text.Select(part => $"U+{(int)part:X4}"))} is U+{(int)theirs[0]:X4} in {encoding.Name}");
                }
            }
        }
    }

    [Fact]
    public void A_noncharacter_with_a_mark_is_a_box()
    {
        var (file, report) = GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4).DrawText("a\uFFFE\u0301b", 0, 0, Helvetica));

        GeneratedText.Content(file).Should().Contain("(a) Tj").And.Contain("(b) Tj");
        report.Diagnostics.Should().ContainSingle().Which.Diagnostic.Message.Should().Contain("U+FFFE");
    }

    [Fact]
    public void A_text_whose_end_comes_back_but_whose_middle_reaches_too_far_is_refused_whole()
    {
        var style = Helvetica with { CharacterSpacing = 2e38, WordSpacing = -3.4e38, Language = (PdfLanguage)"en" };

        GeneratedText.Content(page => FluentActions.Invoking(() => page.DrawText("aa\u4E2D     ", 10, 10, style)).Should().Throw<ArgumentException>()).Should().BeEmpty();
    }

    [Fact]
    public void A_box_that_starts_with_a_space_wraps_and_is_aligned_as_any_other()
    {
        GeneratedText.Generate(document =>
        {
            var page = document.AddPage(PdfPageSize.A4);
            var narrow = new PdfRectangle(0, 0, 12, 100);

            // "ab" and a box of 6 points do not hold in 12.
            page.DrawText("ab \u0E34cd", narrow, Helvetica).Height.Should().Be(page.DrawText("ab\u4E2Dcd", narrow, Helvetica).Height);
        });

        Boxes("abc \u0E34").Should().Equal(Boxes("abc\u4E2D"));

        // All but the characters the box stands for.
        static string[] Boxes(string text) =>
        [
            .. GeneratedText.Content(page => page.DrawText(text, new PdfRectangle(100, 0, 300, 100), Helvetica, block => block.AlignRight()))
                .Where(line => !line.StartsWith("/Span", StringComparison.Ordinal)),
        ];
    }

    [Fact]
    public void Two_fits_are_equal_by_the_characters_left_over()
    {
        var fit = new PdfTextFit(12, "aa bb".AsMemory(3));

        fit.Should().Be(new PdfTextFit(12, "bb".AsMemory()));
        fit.GetHashCode().Should().Be(new PdfTextFit(12, "bb".AsMemory()).GetHashCode());
        fit.Should().NotBe(new PdfTextFit(12, "ba".AsMemory()));
        fit.Should().NotBe(new PdfTextFit(13, "bb".AsMemory()));
        fit.Equals(null).Should().BeFalse();
    }

    [Fact]
    public void A_line_as_wide_as_its_rectangle_with_its_tolerance_holds()
    {
        const double Two = 11.12;
        var width = Two / (1 + 1e-9);

        while (width * (1 + 1e-9) < Two)
        {
            width = Math.BitIncrement(width);
        }

        GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4).DrawText("aa", new PdfRectangle(0, 0, width, 100), Helvetica).Height.Should().Be(12));
    }

    [Theory]
    [InlineData("a  \u4E2D", 0, -3e38, false)]
    [InlineData("a  \u4E2D", 0, -3e38, true, 100)]
    [InlineData("aa\u4E2D   b", 5e37, -1e38, true, 3.4e38)]
    public void A_text_that_reaches_too_far_inside_its_line_is_refused_whole(string text, double characters, double words, bool block, double width = 100)
    {
        var style = Helvetica with { CharacterSpacing = characters, WordSpacing = words };
        var wide = new PdfRectangle(0, 0, width, 100);

        GeneratedText.Content(page =>
        {
            FluentActions.Invoking(() =>
            {
                if (block)
                {
                    page.DrawText(text, wide, style, lines => lines.AlignRight());
                }
                else
                {
                    page.DrawText(text, 0, 0, style);
                }
            }).Should().Throw<ArgumentException>().WithMessage("*reaches farther*");

            // It says nothing of the next one.
            page.DrawText("a", 0, 0, Helvetica);
        }).Should().Contain("(a) Tj").And.NotContain(line => line.Contains("Tw", StringComparison.Ordinal));
    }

    [Fact]
    public void A_text_may_end_with_a_carriage_return() =>
        GeneratedText.Content(page => page.DrawText("a\r", new PdfRectangle(0, 0, 100, 100), Helvetica)).Should().Contain("(a) Tj");

    [Theory]
    [InlineData(64, false)]
    [InlineData(65, true)]
    public void As_many_missing_characters_as_a_message_lists_leave_none_unsaid(int count, bool more)
    {
        var text = string.Concat(Enumerable.Range(0x4E00, count).Select(static code => (char)code));

        GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4).DrawText(text, 0, 0, Helvetica)).Report.Diagnostics
            .Should().ContainSingle().Which.Diagnostic.Message.Contains(" more", StringComparison.Ordinal).Should().Be(more);
    }

    [Fact]
    public void Every_code_point_of_a_missing_cluster_is_named() =>
        GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4).DrawText("\u4E2D\u0301", 0, 0, Helvetica)).Report.Diagnostics
            .Should().ContainSingle().Which.Diagnostic.Message.Should().Contain("U+4E2D").And.Contain("U+0301");

    [Theory]
    [InlineData("1\uFE0F\u20E3", "\u4E2D", "U+20E3", "U+20E3")]
    [InlineData("x\u0301", "\u4E2D", "U+0301", "U+0301")]
    [InlineData("x\u0301", "\u0301", "U+0301", "U+0078, U+0301 together")]
    [InlineData("\u4E2D\u0301", "\u0301", "U+0301, U+4E2D", "U+4E2D")]
    [InlineData("\u00A9\u200D\u00AE", "\u4E2D", "U+00A9, U+00AE", "U+00A9, U+00AE together")]
    public void What_the_font_has_of_a_missing_cluster_is_not_named(string text, string other, string expected, string refused)
    {
        var registry = new PdfFontRegistry(options => options.AddFont(FaceFile.Of("Other", other).ToArray()));

        GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4).DrawText(text, 0, 0, Helvetica), fonts: registry).Report.Diagnostics
            .Should().ContainSingle().Which.Diagnostic.Message.Should().StartWith($"The font Helvetica has no glyph for {expected}: ");
        GeneratedText.Generate(
            document => FluentActions.Invoking(() => document.AddPage(PdfPageSize.A4).DrawText(text, 0, 0, Helvetica)).Should().Throw<ArgumentException>()
                .WithMessage($"Neither the font Helvetica nor one registered has a glyph for {refused}, and*"),
            new PdfGenerationOptions { MissingCharacters = PdfMissingCharacterPolicy.Refuse },
            registry);
    }

    [Fact]
    public void Characters_the_font_lacks_are_refused_by_its_name_alone_where_there_is_no_registry()
    {
        var text = new StandardText();
        text.Begin("a\u4E2D".AsMemory(), new StandardFontResource(StandardFontMetrics.Find("Helvetica")!), null, Helvetica);
        text.AddLine();

        FluentActions.Invoking(text.RefuseMissingCharacters).Should().Throw<ArgumentException>()
            .WithMessage("The font Helvetica has no glyph for U+4E2D, and the options refuse a missing character.*");
    }

    [Fact]
    public void A_character_map_has_a_hundred_characters_a_block_at_most()
    {
        var symbols = string.Concat(Enumerable.Range(0x21, 0xDF).Select(static code => SimpleEncoding.Symbol.CharacterOf((byte)code)).Where(static character => character != '\0'));
        symbols.Length.Should().BeGreaterThan(101);

        var (file, _) = GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4).DrawText(symbols, 0, 0, style => style.UseStandardFont(PdfStandardFont.Symbol)));
        var blocks = System.Text.RegularExpressions.Regex.Matches(System.Text.Encoding.Latin1.GetString(file), "([0-9]+) beginbfchar")
            .Select(static block => int.Parse(block.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)).ToList();

        blocks.Should().HaveCountGreaterThan(1).And.OnlyContain(static count => count <= 100);
    }

    [Fact]
    public void A_page_s_buffer_keeps_the_bounds_its_callers_give()
    {
        using var buffer = new PageContentBuffer(compress: false);

        FluentActions.Invoking(() => buffer.Advance(-1)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => buffer.GetSpan(-1)).Should().Throw<ArgumentOutOfRangeException>();
        var room = buffer.GetSpan().Length;
        FluentActions.Invoking(() => buffer.Advance(room + 1)).Should().Throw<ArgumentOutOfRangeException>();
        buffer.GetSpan(room + 1).Length.Should().BeGreaterThan(room);
        buffer.Finish().Length.Should().Be(0);
        buffer.GetMemory(3).Span[0] = 7;
        buffer.Advance(1);
        buffer.Finish().ToArray().Should().Equal(7);
    }

    [Fact]
    public void A_page_s_buffer_is_let_go_of_with_a_compression_under_way()
    {
        var buffer = new PageContentBuffer(compress: true);
        buffer.Advance(buffer.GetSpan().Length);
        buffer.GetSpan();

        buffer.Dispose();
        FluentActions.Invoking(() => buffer.GetSpan()).Should().Throw<ObjectDisposedException>("what it held is let go of");
    }

    [Fact]
    public void What_is_left_over_is_the_end_of_the_text_given()
    {
        const string Text = "one two three";

        GeneratedText.Generate(document =>
        {
            var left = document.AddPage(PdfPageSize.A4).DrawText(Text, new PdfRectangle(0, 0, 20, 12), Helvetica).Remaining;

            System.Runtime.InteropServices.MemoryMarshal.TryGetString(left, out var whole, out var start, out _).Should().BeTrue();
            whole.Should().BeSameAs(Text);
            start.Should().Be(4);
            document.AddPage(PdfPageSize.A4).DrawText(left, PdfRectangle.A4, Helvetica, block => block.AlignRight()).IsComplete.Should().BeTrue();
            document.AddPage(PdfPageSize.A4).DrawText(left, PdfRectangle.A4, style => style.UseStandardFont(PdfStandardFont.Courier)).IsComplete.Should().BeTrue();
        });
    }

    [Fact]
    public void A_block_draws_or_gives_back_every_character()
    {
        var pieces = Gen.Elements("a", " ", "Wm", "\n", "\r\n", "\u0301", "\u202F", "\u200B", "\u4E2D", "\uD83D\uDE00", "\uD83D", "\u00AD", "\u2028", "\t", "\uFFFE", "\uFFFF", "e\u0301");

        Check.One(
            Config.QuickThrowOnFailure.WithMaxTest(500).WithQuietOnSuccess(true),
            Prop.ForAll(Gen.ArrayOf(pieces).ToArbitrary(), Gen.Choose(1, 80).ToArbitrary(), (parts, width) =>
            {
                var left = string.Concat(parts);
                var drawn = "";

                GeneratedText.Generate(document =>
                {
                    // Two lines a rectangle: what one leaves, the next takes, until nothing is.
                    while (left.Length > 0)
                    {
                        var fit = document.AddPage(PdfPageSize.A4).DrawText(left, new PdfRectangle(0, 0, width, 24), Helvetica);
                        fit.Height.Should().BeOneOf(12, 24);
                        var over = fit.Remaining.ToString();
                        left.Should().EndWith(over).And.NotBe(over);
                        drawn += left[..^over.Length];
                        left = over;
                    }

                    document.AddPage(PdfPageSize.A4);
                });

                return drawn == string.Concat(parts);
            }));
    }

    /// <summary>What a block took, whose text left over is compared as a string.</summary>
    private static (double Height, string Remaining) Of(PdfTextFit fit) => (fit.Height, fit.Remaining.ToString());
}
