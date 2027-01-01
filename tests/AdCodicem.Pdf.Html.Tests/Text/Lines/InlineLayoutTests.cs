using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Tests.Layout;
using AdCodicem.Pdf.Html.Text;
using AdCodicem.Pdf.Html.Text.Lines;
using AdCodicem.Pdf.Tests;
using AdCodicem.Pdf.Tests.Fonts;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Html.Tests.Text.Lines;

/// <summary>The lines of a content as a whole: from page to page, whatever its text, and what is said of its fonts.</summary>
[Collection(nameof(HeldMemoryTests))]
public sealed class InlineLayoutTests
{
    private static readonly byte[] Font = TestFonts.Read(TestFonts.NotoSans).ToArray();

    private static readonly int Letter = ShapingBench.Ids(ShapingBench.Shape("a", "font-family: 'Noto Sans'")[0])[0];

    /// <summary>What a text is made of in the properties below: each is whole, and may come after any other.</summary>
    private static readonly string[] Parts =
    [
        "a ", "office ", "AVAVA", "To. ", "unbreakablewordoflettersonly", "hy\u00ADphen\u00ADation ", "\u00A0", "  ", "<br>", "e\u0301", "\U0001F469\u200D\U0001F469 ", "日本語。", "שלום ", "سلام ", "1 234,50 € ",
        "<b>bold </b>", "<i style=\"padding: 0 3px\">in a box </i>", "<span style=\"border: 1px solid; margin: 2px\">b<u>o</u>x</span>", "<span style=\"white-space: nowrap\"> not cut </span>", "<span></span>",
        "<img style=\"width: 9px; height: 30px\">", "<span style=\"white-space: pre-wrap\">a\tb  \n c</span>", "<span style=\"text-transform: uppercase\">straße ﬃ </span>", "<span style=\"vertical-align: top; font-size: 20px\">top</span>",
        "<span style=\"display: inline-block\">in <b>it</b></span>", "<span style=\"overflow-wrap: anywhere\">somewhereelse</span>", "<span style=\"box-decoration-break: clone; padding: 2px\">cloned in two </span>",
    ];

    private static readonly string[] Styles =
        ["", "white-space: pre-wrap", "white-space: nowrap", "overflow-wrap: anywhere", "word-break: break-all", "text-indent: 15px", "text-wrap: balance", "text-align: center", "line-clamp: 3", "text-overflow: ellipsis; overflow: hidden", "text-indent: 9px hanging each-line"];

    private static Arbitrary<(string Body, int Width)> Bodies => (
        from parts in Gen.Elements(Parts).NonEmptyListOf()
        from style in Gen.Elements(Styles)
        from width in Gen.Choose(1, 200)
        select ($"<div style=\"{style}\">x{string.Concat(parts)}</div>", width)).ToArbitrary();

    /// <summary>A page takes some lines and lets go of the others: the next asks for them again, and has them as they were.</summary>
    [Fact]
    public void A_text_goes_on_from_any_of_its_lines_as_if_it_had_not_stopped() => Prop.ForAll(Bodies, static given =>
    {
        using var bench = new LineBench();
        var content = ContentOf(given.Body);
        var around = new ContainingBlock(LayoutUnit.Of(given.Width), null);
        var whole = bench.Lines.LayOut(content, default, around, bench.Boxes).ToList();

        for (var from = 0; from < whole.Count - 1; from++)
        {
            // What is left behind by one that stops is what the next starts with.
            var rest = bench.Lines.LayOut(content, whole[from].Line.Next, around, bench.Boxes).Take((from % 3) + 1).ToList();

            rest.Select(Say).Should().Equal(whole.Skip(from + 1).Take(rest.Count).Select(Say));
            rest[0].Top.Should().Be(LayoutUnit.Zero);
        }

        bench.Lines.LayOut(content, whole.Count == 0 ? default : whole[^1].Line.Next, around, bench.Boxes).Should().HaveCount(0);
    }).Check(Config.QuickThrowOnFailure.WithMaxTest(300));

    /// <summary>Nothing is lost but the spaces at the ends of lines, and nothing is written twice; no line is longer than its block where something in it lets it end before.</summary>
    [Fact]
    public void Lines_have_the_whole_of_their_text() => Prop.ForAll(Bodies, static given =>
    {
        if (given.Body.Contains("clamp", StringComparison.Ordinal) || given.Body.Contains("ellipsis", StringComparison.Ordinal))
        {
            return;
        }

        using var bench = new LineBench();
        var content = ContentOf(given.Body);
        var lines = bench.Lines.LayOut(content, default, new ContainingBlock(LayoutUnit.Of(given.Width), null), bench.Boxes).ToList();

        Letters(string.Concat(lines.Select(static line => LineBench.TextOf(line.Line)))).Should().Be(Letters(content.Text.Replace(InlineContent.Object, '#')));
        lines.Zip(lines.Skip(1)).Should().OnlyContain(static pair => pair.First.Line.Next.Text < pair.Second.Line.Next.Text && pair.Second.Top == pair.First.Top + pair.First.Line.Height);
        bench.Lines.Measure(content, null, bench.Boxes).Should().Match<IntrinsicSizes>(static sizes => sizes.Least <= sizes.Most);
    }).Check(Config.QuickThrowOnFailure.WithMaxTest(300));

    /// <summary>A content whose lines are asked for, then dropped, and asked for from before where they were: a page is laid out again.</summary>
    [Fact]
    public void Lines_may_be_asked_for_again_from_before()
    {
        using var bench = new LineBench();
        var content = ContentOf($"<div>{string.Concat(Enumerable.Range(0, 20_000).Select(static i => $"{i} "))}</div>");
        var around = new ContainingBlock(LayoutUnit.Of(300), null);
        var lines = bench.Lines.LayOut(content, default, around, bench.Boxes).ToList();
        lines.Should().HaveCountGreaterThan(1000);

        foreach (var from in (int[])[900, 3, 500, 499, 0, 1000])
        {
            bench.Lines.LayOut(content, lines[from].Line.Next, around, bench.Boxes).Take(40).Select(Say).Should().Equal(lines.Skip(from + 1).Take(40).Select(Say));
        }
    }

    /// <summary>A text of many pages has the glyphs of a few of them.</summary>
    [Fact]
    public void Glyphs_are_let_go_once_their_lines_are_made()
    {
        using var bench = new LineBench();
        var content = ContentOf($"<div>{string.Concat(Enumerable.Repeat("some words of a long text ", 20_000))}</div>");

        foreach (var _ in bench.Lines.LayOut(content, default, new ContainingBlock(LayoutUnit.Of(400), null), bench.Boxes))
        {
            (content.Lines?.Runs.Sum(static run => run.Length) ?? 0).Should().BeLessThanOrEqualTo(4 * TextShaper.MostShaped);
        }

        content.Lines.Should().BeNull();
    }

    [Theory]
    [InlineData("a word<br>another")]
    [InlineData("")]
    public void The_lines_of_a_block_are_as_its_style_has_them_whatever_its_place(string text)
    {
        using var bench = new LineBench();

        bench.LinesIn($"<div>{text}<span></span></div>").Should().HaveCount(text.Length == 0 ? 0 : 2);
    }

    /// <summary>A font is named once, however many lines it is in.</summary>
    [Fact]
    public void A_font_whose_tables_are_wrong_is_named_once()
    {
        using var bench = new LineBench(FontsWith(LayoutTables.Substitution(Letter)));

        bench.LinesIn($"<div style=\"width: 30px; font-family: 'Noto Sans'\">{string.Concat(Enumerable.Repeat("aa ", 50))}</div><p style=\"font-family: 'Noto Sans'\">a</p>").Should().HaveCountGreaterThan(10);

        bench.Findings.Should().ContainSingle().Which.Should().Match<PdfRenderFinding>(static finding =>
            finding.Code == PdfDiagnosticCode.TextLayoutTablesIgnored && finding.Severity == PdfDiagnosticSeverity.Warning && finding.Message.Contains("NotoSans", StringComparison.Ordinal));
    }

    [Fact]
    public void A_font_that_asks_for_too_much_work_is_named_once_or_stops_the_document()
    {
        var fonts = FontsWith(LayoutTables.Context(Letter, lookups: 14, rules: 20_000, padding: 0));
        var body = $"<div style=\"width: 100px; font-family: 'Noto Sans'\">{string.Concat(Enumerable.Repeat(new string('a', 200) + " ", 5))}</div>";
        using var bench = new LineBench(fonts);

        bench.LinesIn(body).Should().HaveCount(5);

        bench.Findings.Should().ContainSingle().Which.Should().Match<PdfRenderFinding>(static finding =>
            finding.Code == PdfDiagnosticCode.LimitShapingCost && finding.Message.Contains(nameof(PdfRenderLimits.MaxShapingStepsPerCharacter), StringComparison.Ordinal));

        using var strict = new LineBench(fonts, PdfRenderOptions.Default with { ThrowOnLimit = true });
        strict.Invoking(one => one.LinesIn(body)).Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCode.LimitShapingCost);
    }

    [Fact]
    public void Lines_stop_where_they_are_asked_to()
    {
        using var source = new CancellationTokenSource();
        using var bench = new LineBench(cancellationToken: source.Token);
        using var lines = bench.Lines.LayOut(ContentOf("<div>a b c</div>"), default, new ContainingBlock(LayoutUnit.Of(1), null), bench.Boxes).GetEnumerator();
        lines.MoveNext().Should().BeTrue();

        source.Cancel();

        lines.Invoking(static one => one.MoveNext()).Should().Throw<OperationCanceledException>();
    }

    public static TheoryData<string, string> Hostile => new()
    {
        { "a word as long as the text", $"<div style=\"width: 50px; overflow-wrap: anywhere\">{new string('a', 200_000)}</div>" },
        { "a word that never ends its line", $"<div style=\"width: 50px\">{new string('a', 200_000)}</div>" },
        { "letters that take no room", $"<div style=\"width: 50px; letter-spacing: -7.1px; overflow-wrap: anywhere\">{new string('a', 200_000)}</div>" },
        { "words that take no room", $"<div style=\"width: 7px; font-size: 1px; word-spacing: -0.25px; letter-spacing: -0.45px\">{string.Concat(Enumerable.Repeat("a ", 100_000))}</div>" },
        { "letters of no size", $"<div style=\"width: 0; font-size: 0; overflow-wrap: anywhere\">{new string('a', 100_000)}</div>" },
        { "places to end a line at, and nothing else", $"<div style=\"width: 10px\">A{new string('\u200B', 200_000)}V</div>" },
        { "soft hyphens", $"<div style=\"width: 10px\">A{new string('\u00AD', 200_000)}V</div>" },
        { "soft hyphens between letters that take no room", $"<div style=\"width: 1px\">{string.Concat(Enumerable.Repeat("\u2061\u00AD", 100_000))}W</div>" },
        { "soft hyphens between letters drawn over each other", $"<div style=\"width: 3px; letter-spacing: -7.1015625px\">{string.Concat(Enumerable.Repeat("a\u00AD", 100_000))}{new string('W', 32)}</div>" },
        { "ends of lines", $"<div style=\"white-space: pre; width: 50px\">{new string('\n', 100_000)}</div>" },
        { "tabs", $"<div style=\"white-space: pre-wrap; width: 100px\">{new string('\t', 100_000)}</div>" },
        { "spaces that are kept", $"<div style=\"white-space: pre-wrap; width: 100px; text-align: right\">a{new string(' ', 200_000)}</div>" },
        { "marks on one letter", $"<div style=\"width: 10px; overflow-wrap: anywhere\">a{new string('\u0301', 100_000)}</div>" },
        { "marks of two units on one letter", $"<div style=\"width: 10px; overflow-wrap: anywhere\">a{string.Concat(Enumerable.Repeat("\U0001D165", 50_000))}</div>" },
        { "a text balanced", $"<div style=\"width: 500px; text-wrap: balance\">{string.Concat(Enumerable.Repeat("ab ", 100_000))}</div>" },
        { "a line cut at its edge", $"<div style=\"width: 50px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; letter-spacing: -7.1px\">{new string('a', 100_000)}</div>" },
        { "boxes of nothing", $"<div style=\"width: 50px\">{string.Concat(Enumerable.Repeat("<i></i>", 50_000))}a</div>" },
        { "boxes around each letter", $"<div style=\"width: 50px\">{string.Concat(Enumerable.Repeat("<i style=\"padding: 1px\">a</i> ", 20_000))}</div>" },
        { "boxes in boxes over many lines", $"<div style=\"width: 1px\">{string.Concat(Enumerable.Repeat("<u>", 300))}{string.Concat(Enumerable.Repeat("a ", 2_000))}</div>" },
        { "lines of all ends in turn", $"<div style=\"white-space: pre; width: 50px\">{string.Concat(Enumerable.Repeat("a\u2028\u2029\v\u0085\n", 20_000))}</div>" },
        { "a heading without end balanced", $"<div style=\"width: 500px; text-wrap: balance\">{string.Concat(Enumerable.Repeat("ab ", 100_000))}<br>{string.Concat(Enumerable.Repeat("ab ", 100_000))}</div>" },
        { "lines in lines", $"<div style=\"width: 50px\">{string.Concat(Enumerable.Repeat("<span style=\"display: inline-block\">a ", 150))}</div>" },
        { "a hyphen as long as the text", $"<div style=\"width: 5px; hyphenate-character: '{new string('-', 20_000)}'\">{string.Concat(Enumerable.Repeat("a\u00AD", 20_000))}</div>" },
        { "a mark of what is cut as long as the text", $"<div style=\"width: 5px; overflow: hidden; white-space: pre; text-overflow: '{new string('-', 20_000)}'\">{string.Concat(Enumerable.Repeat("aaaa\n", 10_000))}</div>" },
    };

    [Theory]
    [MemberData(nameof(Hostile))]
    public void A_text_made_to_be_slow_is_put_in_lines_in_time(string what, string body)
    {
        // The lines are asked for here: a box is laid out on a thread of its own, whose time is not that of this one.
        using var bench = new LineBench();
        var content = ContentOf(body);
        var width = LayoutUnit.Of(WidthIn(body));
        var before = ThreadCpuTime.Used;

        bench.Lines.LayOut(content, default, new ContainingBlock(width, null), bench.Boxes).Count().Should().BePositive();
        bench.Lines.Measure(content, null, bench.Boxes);

        (ThreadCpuTime.Used - before).Should().BeLessThan(TimeSpan.FromSeconds(10), what);
    }

    /// <summary>A page may be narrower than the one before, and ask again for a line that had no room there: what is kept of the text says the same as a text read anew.</summary>
    [Fact]
    public void A_text_goes_on_in_another_width_from_a_line_already_made()
    {
        const string Body = "<div><u>one two three four <b style=\"padding: 3px\">five six seven</b> eight nine ten</u></div>";
        using var bench = new LineBench();
        var content = ContentOf(Body);
        var first = LinesFrom(content, default, 90).Take(3).ToList();

        LinesFrom(content, first[0].Line.Next, 40).Select(LineBench.SayLine).Should().Equal(LinesFrom(ContentOf(Body), first[0].Line.Next, 40).Select(LineBench.SayLine)).And.HaveCountGreaterThan(3);

        IEnumerable<PlacedLine> LinesFrom(InlineContent of, InlinePlace from, int width) => bench.Lines.LayOut(of, from, new ContainingBlock(LayoutUnit.Of(width), null), bench.Boxes);
    }

    /// <summary>A line keeps no more of the boxes that go over the whole of it than one of them takes: five hundred over many lines would else take a hundred times what their letters do.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("vertical-align: top")]
    [InlineData("vertical-align: middle; padding: 1px 0; box-decoration-break: clone")]
    public void Lines_in_many_boxes_take_little_more_than_lines_in_one(string style)
    {
        var (one, many) = (SizeOf(1), SizeOf(400));

        many.Should().BeLessThan(2 * one);

        long SizeOf(int depth)
        {
            using var bench = new LineBench();
            var content = ContentOf($"<div>{string.Concat(Enumerable.Repeat($"<u style=\"line-height: 0; {style}\">", depth))}{string.Concat(Enumerable.Repeat("a ", 2_000))}</div>");
            List<PlacedLine> lines = [.. bench.Lines.LayOut(content, default, new ContainingBlock(LayoutUnit.Of(1), null), bench.Boxes).Take(100)];
            var before = GC.GetTotalMemory(forceFullCollection: true);
            lines.AddRange(bench.Lines.LayOut(content, lines[^1].Line.Next, new ContainingBlock(LayoutUnit.Of(1), null), bench.Boxes));
            var size = GC.GetTotalMemory(forceFullCollection: true) - before;
            lines.Should().HaveCount(2_000);

            return size;
        }
    }

    /// <summary>The boxes that go over the whole of a line are made each time they are read, in any way.</summary>
    [Fact]
    public void The_boxes_over_a_line_are_read_as_others_are()
    {
        using var bench = new LineBench();
        var line = bench.LinesIn("<div style=\"width: 30px; overflow: hidden; text-overflow: ellipsis\"><i id=\"one\"><b id=\"two\">aaaaaa bbbbbb cc</b></i></div>")[1].Fragment;

        line.Children.Should().HaveCount(2);
        line.Children[0].Fragment.Should().BeOfType<InlineBoxFragment>().Which.Box.Source.Element.Id.Should().Be("one");
        line.Children[0].Fragment.Children[0].Fragment.Should().BeOfType<InlineBoxFragment>().Which.Box.Source.Element.Id.Should().Be("two");
        line.Children[1].Fragment.Should().BeOfType<TextFragment>().Which.Run.Shaped.Run.Text.Should().Be("\u2026");
        line.Reach.Should().Be(Fragment.ReachOf(line.Height, line.Children));
    }

    /// <summary>A text past what is kept of its glyphs goes on from a line that has none.</summary>
    [Theory]
    [InlineData("<br><br>b")]
    [InlineData("<br><br><br>b")]
    [InlineData("<br><span style=\"white-space: pre\">\tb</span>")]
    public void A_line_without_a_letter_may_start_far_in_a_text(string end)
    {
        using var bench = new LineBench();

        bench.TextsIn($"<div>{new string('a', 2 * TextShaper.MostShaped)}{end}</div>")[^1].Trim().Should().Be("b");
    }

    /// <summary>After an end of a line that ends the text there is no other line, for a page that starts there too.</summary>
    [Fact]
    public void A_page_that_starts_at_the_end_of_a_text_has_no_line()
    {
        using var bench = new LineBench();

        bench.Lines.LayOut(ContentOf("<div>a<br></div>"), new InlinePlace(2, 1, 0), new ContainingBlock(LayoutUnit.Of(10), null), bench.Boxes).Should().BeEmpty();
    }

    /// <summary>A hyphen is a plain one where no font has the other, and a font that says little has what most have.</summary>
    [Fact]
    public void A_font_may_lack_a_hyphen_and_the_height_of_its_small_letters()
    {
        var font = TestFonts.Read(TestFonts.NotoSansArabic).ToArray();
        LayoutTables.Find(font, "OS/2").Length.Should().BeGreaterThan(86);
        font.AsSpan(LayoutTables.Find(font, "OS/2").Offset, 2).Clear();
        var fonts = new PdfFontRegistry(builder => builder.AddFont(font));
        using var bench = new LineBench(fonts);

        bench.TextsIn("<div style=\"width: 1px\">\u0628\u00AD\u0628<img style=\"width: 2px; vertical-align: middle\"></div>").Should().Equal("\u0628\u00AD", "\u0628", "#");
        LineFont.Of(fonts.Faces[0], 10).XHeight.Should().Be(5);
    }

    private static double WidthIn(string body) => double.Parse(body[(body.IndexOf("width: ", StringComparison.Ordinal) is var at and >= 0 ? at + 7 : throw new ArgumentException("A body says its width."))..].Split("px")[0].Split(';')[0], CultureInfo.InvariantCulture);

    private static InlineContent ContentOf(string body) => ((BlockBox)((BlockChildren)new LayoutBench().BodyOf(body).Content.Value!).Single()).Content.Value as InlineContent ?? throw new InvalidOperationException(body);

    private static string Letters(string text) => string.Concat(text.Where(static letter => letter is not (' ' or '\t' or '\n' or '\u00AD' or '\u200B'))).Replace("STRASSE", "straße", StringComparison.Ordinal).Replace("FFI", "ﬃ", StringComparison.Ordinal);

    private static string Say(PlacedLine line) => LineBench.Say(new PlacedFragment(line.Left, LayoutUnit.Zero, line.Line)) + " " + line.Line.Next;

    private static PdfFontRegistry FontsWith(byte[] table) => new(builder => builder.AddLiberationFonts().AddFont(LayoutTables.With(Font, "GSUB", table)));
}
