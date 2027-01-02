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

        // What is read from right to left is drawn in another order than it is written in.
        var (drawn, written) = (Letters(string.Concat(lines.Select(static line => LineBench.TextOf(line.Line)))), Letters(content.Text.Replace(InlineContent.Object, '#')));
        (BidiLevels.MayTurn(written) ? string.Concat(drawn.Order()) : drawn).Should().Be(BidiLevels.MayTurn(written) ? string.Concat(written.Order()) : written);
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

    /// <summary>A page that goes on far from where the one before ended lets go of what that one had.</summary>
    [Fact]
    public void Glyphs_are_made_for_the_lines_asked_for_alone()
    {
        using var bench = new LineBench();
        var around = new ContainingBlock(LayoutUnit.Of(400), null);
        var content = ContentOf($"<div>{string.Concat(Enumerable.Repeat("some words of a long text ", 2_000))}</div>");
        var lines = bench.Lines.LayOut(content, default, around, bench.Boxes).ToList();

        foreach (var from in (int[])[0, 300, 20, 500])
        {
            bench.Lines.LayOut(content, lines[from].Line.Next, around, bench.Boxes).First().Line.Height.Should().BeGreaterThan(LayoutUnit.Zero);
            content.Lines!.Runs.Sum(static run => run.Length).Should().BeInRange(1, 2 * TextShaper.MostShaped);
        }

        // Nor are those before them made to be let go.
        content = ContentOf($"<div>{string.Concat(Enumerable.Repeat("some words of a long text ", 20_000))}</div>");
        bench.Lines.LayOut(content, default, around, bench.Boxes).First().Line.Height.Should().BeGreaterThan(LayoutUnit.Zero);
        var before = GC.GetAllocatedBytesForCurrentThread();
        bench.Lines.LayOut(content, new InlinePlace(400_000, 9_000, 0, 0), around, bench.Boxes).First().Line.Height.Should().BeGreaterThan(LayoutUnit.Zero);
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(4_000_000);

        content = ContentOf($"<div>{string.Concat(Enumerable.Repeat("some words of a long text ", 2 * TextShaper.MostShaped / 30))}</div>");
        bench.Lines.LayOut(content, default, around, bench.Boxes).First().Line.Height.Should().BeGreaterThan(LayoutUnit.Zero);
        content.Lines!.Runs.Sum(static run => run.Length).Should().BeInRange(1, TextShaper.MostShaped);
    }

    /// <summary>Lines that end where the text is cut for its glyphs let go of those before as others do, where they are measured alone.</summary>
    [Fact]
    public void Glyphs_are_let_go_by_what_measures_a_text()
    {
        using var bench = new LineBench();
        using var shaper = new TextShaper(ShapingBench.Fonts, ShapingLimit.Default, new ShapeCache());
        var text = new LineText(ContentOf($"<div style=\"white-space: pre\">{string.Concat(Enumerable.Repeat(new string('x', 3_000) + "\n", 50))}</div>"));
        var finder = new LineFinder(new MeasuredLines(text, null, isLeast: false, bench.Boxes, new LineFonts(ShapingBench.Fonts, shaper), shaper, new WordHyphens(null, new Rendering.RenderFindings(1)), TestContext.Current.CancellationToken));

        for (int? place = 0; place is { } start;)
        {
            var end = finder.Find(start, double.PositiveInfinity, 0, mayHyphenate: true)!.Value;
            text.Runs.Sum(static run => run.Length).Should().BeInRange(1, 4 * TextShaper.MostShaped);
            place = end.IsLast ? null : end.Place;
        }
    }

    /// <summary>A line as long as its text has the place of each of its letters: they are not copied again for each part of it.</summary>
    [Fact]
    public void The_room_for_a_long_line_grows_by_as_much_as_it_has()
    {
        using var shaper = new TextShaper(ShapingBench.Fonts, ShapingLimit.Default, new ShapeCache());
        var text = new LineText(ContentOf($"<div>{new string('x', 100 * TextShaper.MostShaped)}</div>"));
        var rooms = new HashSet<int>();

        for (var place = 0; place < text.Text.Length; place += TextShaper.MostShaped)
        {
            text.ShapeTo(place, shaper, TestContext.Current.CancellationToken);
            rooms.Add(text.Room);
        }

        rooms.Should().HaveCountLessThan(12);
    }

    /// <summary>A page that starts where a block has all of its lines has no other.</summary>
    [Fact]
    public void A_page_after_the_last_line_a_block_may_have_has_none()
    {
        using var bench = new LineBench();

        bench.Lines.LayOut(ContentOf("<div style=\"line-clamp: 2\">a b c</div>"), new InlinePlace(2, 2, 0, 0), new ContainingBlock(LayoutUnit.Of(1), null), bench.Boxes).Should().BeEmpty();
    }

    /// <summary>A page that takes the last line and asks for no other leaves nothing behind.</summary>
    [Fact]
    public void The_last_line_lets_go_of_the_text()
    {
        using var bench = new LineBench();
        var content = ContentOf("<div>a</div>");

        bench.Lines.LayOut(content, default, new ContainingBlock(LayoutUnit.Of(100), null), bench.Boxes).First().Line.Height.Should().BeGreaterThan(LayoutUnit.Zero);

        content.Lines.Should().BeNull();
    }

    /// <summary>A document has as many sizes as it wishes: the fonts of a few are kept.</summary>
    [Fact]
    public void Of_styles_without_end_few_are_kept()
    {
        using var bench = new LineBench();
        var body = $"<div style=\"width: 1px\">{string.Concat(Enumerable.Range(1, LineFonts.MostKept + 20).Select(static size => $"<b style=\"font-size: {size}px\">a\u00ADb</b>"))}</div>";

        bench.TextsIn(body).Should().HaveCount(LineFonts.MostKept + 21);

        bench.Lines.Fonts.Kept.Should().Match<(int Fonts, int Texts)>(static kept => kept.Fonts > 0 && kept.Fonts <= LineFonts.MostKept && kept.Texts > 0 && kept.Texts <= LineFonts.MostKept);
    }

    /// <summary>A line has as many letters as there is room for, as they are drawn on it: the kerning with those of the lines around it is not counted.</summary>
    [Theory]
    [InlineData(45, "AVATVAWAYAVTA")]
    [InlineData(50.5, "AVATVAWAYAVTA")]
    [InlineData(61, "AVATVAWAYAVTA")]
    [InlineData(118, "AVATVAWAYAVTA")]
    [InlineData(70, "AVAVAVnnnnnn")]
    [InlineData(72, "AVAVAVnnnnnn")]
    [InlineData(74, "AVAVAVnnnnnn")]
    [InlineData(76, "AVAVAVnnnnnn")]
    [InlineData(78, "AVAVAVnnnnnn")]
    [InlineData(80, "AVAVAVnnnnnn")]
    [InlineData(82, "AVAVAVnnnnnn")]
    [InlineData(84, "AVAVAVnnnnnn")]
    public void A_line_cut_within_a_kerning_is_as_full_as_it_can_be(double width, string word)
    {
        const string Style = "font-family: serif";
        var text = string.Concat(Enumerable.Repeat(word, 100));

        var lines = LineBench.Break($"<div style=\"{Style}; width: {width.ToString(CultureInfo.InvariantCulture)}px; overflow-wrap: anywhere\">{text}</div>").Split('|');

        lines.Should().HaveCountGreaterThan(70);
        string.Concat(lines).Should().Be(text);

        foreach (var (line, next) in lines.Zip(lines.Skip(1)))
        {
            Shaped(line, Style, 0, line.Length).Should().BeLessThanOrEqualTo(width + (1d / 64));
            Shaped(line + next[0], Style, 0, line.Length + 1).Should().BeGreaterThan(width);
        }
    }

    [Fact]
    public void A_text_too_long_by_what_can_be_seen_is_cut()
    {
        var width = Shaped("one two", "font-family: serif", 0, 7);

        LineBench.Break(string.Create(CultureInfo.InvariantCulture, $"<div style=\"width: {width}px\">one two</div>")).Should().Be("one two");
        LineBench.Break(string.Create(CultureInfo.InvariantCulture, $"<div style=\"width: {width - 0.1}px\">one two</div>")).Should().Be("one|two");
    }

    /// <summary>What the widest line there can be takes, and the least.</summary>
    [Fact]
    public void A_text_is_measured_as_its_lines_are_made()
    {
        // The kerning of a letter with a space that is not shown is not in it.
        Measure("<div style=\"font-family: sans-serif\">A <br></div>").Should().Be(Measure("<div style=\"font-family: sans-serif\">A</div>"));
        Measure("<div style=\"font-family: sans-serif\">i A \u2028i</div>").Should().Be(Measure("<div style=\"font-family: sans-serif\">i A</div>"));

        // Spaces that are kept are, where there is room for them.
        Measure("<div style=\"white-space: pre-wrap\">a   \n</div>").Most.Should().BeGreaterThan(Measure("<div style=\"white-space: pre-wrap\">a\n</div>").Most);

        // A line that is set in may be longer alone than the text is where nothing cuts it.
        Measure("<div style=\"text-indent: 50px hanging\">a b</div>").Should().Match<IntrinsicSizes>(static sizes => sizes.Least == sizes.Most && sizes.Most > LayoutUnit.Of(50));

        static IntrinsicSizes Measure(string body)
        {
            using var bench = new LineBench();

            return bench.Lines.Measure(ContentOf(body), null, bench.Boxes);
        }
    }

    /// <summary>A box may be measured and never laid out.</summary>
    [Fact]
    public void A_font_whose_tables_are_wrong_is_named_by_what_measures_a_text()
    {
        using var bench = new LineBench(FontsWith(LayoutTables.Substitution(Letter)));

        bench.Lines.Measure(ContentOf("<div style=\"font-family: 'Noto Sans'\">a</div>"), null, bench.Boxes);

        bench.Findings.Should().ContainSingle().Which.Count.Should().Be(1);
    }

    [Fact]
    public void A_character_of_two_units_is_drawn_whole_wherever_its_text_is_cut()
    {
        using var bench = new LineBench();
        var content = ContentOf($"<div>a{string.Concat(Enumerable.Repeat("\U0001D165", TextShaper.MostShaped))}</div>");

        var line = bench.Lines.LayOut(content, default, new ContainingBlock(LayoutUnit.Of(100), null), bench.Boxes).Should().ContainSingle().Subject.Line;

        line.Children.Should().HaveCountGreaterThan(1).And.OnlyContain(static child => !char.IsLowSurrogate(((TextFragment)child.Fragment).Run.Shaped.Run.Text[0]));
    }

    /// <summary>The middle of what one glyph draws is no text of its own.</summary>
    [Fact]
    public void A_box_within_a_ligature_has_no_text()
    {
        using var bench = new LineBench();
        var line = bench.LinesIn("<div style=\"font-family: 'Noto Sans'\">of<u>f</u>ice</div>").Should().ContainSingle().Subject.Fragment;

        var texts = Texts(line).ToList();

        string.Concat(texts).Should().Be("office");
        texts.Should().NotContain(string.Empty);

        static IEnumerable<string> Texts(Fragment of) => of.Children.SelectMany(static child => child.Fragment is TextFragment { Run.Shaped.Run.Text: var text } ? [text] : Texts(child.Fragment));
    }

    /// <summary>A list item without a text has a marker, which may have no line either.</summary>
    [Theory]
    [InlineData("display: list-item; list-style-position: inside")]
    [InlineData("display: list-item; list-style-type: disc; margin-left: 20px")]
    [InlineData("display: list-item; list-style-type: none")]
    [InlineData("display: list-item; list-style-type: ''; margin-left: 20px")]
    [InlineData("display: list-item; list-style-type: ' '; margin-left: 20px")]
    public void A_box_of_an_item_without_a_text_stands_on_the_line(string style) =>
        LineBench.Break($"<div><span style=\"display: inline-block\"><span style=\"{style}\"></span></span>x</div>").Should().StartWith("#x");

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
            finding.Code == PdfDiagnosticCode.TextLayoutTablesIgnored && finding.Severity == PdfDiagnosticSeverity.Warning && finding.Message.Contains("NotoSans", StringComparison.Ordinal) && finding.Count == 1);
    }

    [Fact]
    public void A_font_that_asks_for_too_much_work_is_named_once_or_stops_the_document()
    {
        var fonts = FontsWith(LayoutTables.Context(Letter, lookups: 14, rules: 20_000, padding: 0));
        var body = $"<div style=\"width: 100px; font-family: 'Noto Sans'\">{string.Concat(Enumerable.Repeat(new string('a', 200) + " ", 5))}</div>";
        using var bench = new LineBench(fonts);

        bench.LinesIn(body).Should().HaveCount(5);

        bench.Findings.Should().ContainSingle().Which.Should().Match<PdfRenderFinding>(static finding =>
            finding.Code == PdfDiagnosticCode.LimitShapingCost && finding.Message.Contains(nameof(PdfRenderLimits.MaxShapingStepsPerCharacter), StringComparison.Ordinal) && finding.Count == 1);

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
        { "letters that all join, none safe to part from the next", $"<div style=\"width: 50px; overflow-wrap: anywhere\">{new string('\u0628', 200_000)}</div>" },
        { "letters drawn over each other, each kerned with the next", $"<div style=\"width: 10px; overflow-wrap: anywhere; letter-spacing: {-Shaped("AVA", "font-family: serif", 1, 2):R}px\">{string.Concat(Enumerable.Repeat("AV", 50_000))}</div>" },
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
        { "boxes in boxes read in turn, on a line", $"<div style=\"width: 30000px; white-space: nowrap\">{string.Concat(Enumerable.Repeat("<u>", 300))}{string.Concat(Enumerable.Repeat("a \u05D0 ", 50_000))}</div>" },
        { "boxes in boxes parted on each of many lines", $"<div dir=\"rtl\" style=\"width: 30px\">{string.Concat(Enumerable.Repeat("<u>\u05D0 ", 150))}{string.Concat(Enumerable.Repeat("a \u05D0 ", 20_000))}</div>" },
        { "boxes that each turn what the one around them does", $"<div style=\"width: 100px\">{string.Concat(Enumerable.Range(0, 300).Select(static level => $"<bdo dir=\"{(level % 2 == 0 ? "rtl" : "ltr")}\">a"))}{string.Concat(Enumerable.Repeat("a \u05D0 ", 20_000))}</div>" },
        { "boxes parted by what is in those after them", $"<div style=\"width: 30000px; white-space: nowrap\">{string.Concat(Enumerable.Repeat($"{string.Concat(Enumerable.Repeat("<u>", 250))}\u05D0 1{string.Concat(Enumerable.Repeat("</u>", 250))}", 2_000))}</div>" },
        { "paragraphs in boxes that each turn what the one around them does", $"<div style=\"width: 100px; white-space: pre\">{string.Concat(Enumerable.Range(0, 300).Select(static level => $"<bdo dir=\"{(level % 2 == 0 ? "rtl" : "ltr")}\">"))}{string.Concat(Enumerable.Repeat("a\n", 20_000))}</div>" },
        { "isolates of nothing", $"<div style=\"width: 50px\">{string.Concat(Enumerable.Repeat("<bdi></bdi>", 50_000))}\u05D0</div>" },
        { "a line read both ways cut at its edge", $"<div dir=\"rtl\" style=\"width: 50px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap\">{string.Concat(Enumerable.Repeat("<u>a \u05D0 </u>", 50_000))}</div>" },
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
        // What the tests before left behind may be let go of in the middle of a measure, which is made three times.
        var (one, many) = (Enumerable.Range(0, 3).Max(_ => SizeOf(1)), Enumerable.Range(0, 3).Min(_ => SizeOf(400)));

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

    /// <summary>A box without a text is on the line after the last end of one, which a page may start at.</summary>
    [Fact]
    public void A_page_may_start_at_a_box_past_the_end_of_a_long_text()
    {
        var body = $"<div style=\"white-space: pre\">{string.Concat(Enumerable.Repeat("aaa\n", TextShaper.MostShaped))}<i style=\"padding: 1px\"></i></div>";
        using var bench = new LineBench();
        var around = new ContainingBlock(LayoutUnit.Of(100), null);
        var lines = bench.Lines.LayOut(ContentOf(body), default, around, bench.Boxes).ToList();

        bench.Lines.LayOut(ContentOf(body), lines[^2].Line.Next, around, bench.Boxes).Select(Say).Should().Equal(Say(lines[^1]));
    }

    /// <summary>After an end of a line that ends the text there is no other line, for a page that starts there too.</summary>
    [Fact]
    public void A_page_that_starts_at_the_end_of_a_text_has_no_line()
    {
        using var bench = new LineBench();

        bench.Lines.LayOut(ContentOf("<div>a<br></div>"), new InlinePlace(2, 1, 0, 0), new ContainingBlock(LayoutUnit.Of(10), null), bench.Boxes).Should().BeEmpty();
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

        bench.TextsIn("<div style=\"width: 1px\">\u0628\u00AD\u0628<img style=\"width: 2px; vertical-align: middle\"></div>").Should().Equal("\u00AD\u0628", "\u0628", "#");
        LineFont.Of(fonts.Faces[0], 10).XHeight.Should().Be(5);
        LineFont.Of(fonts.Faces[0], 1e300).Ascent.Should().Be(AdCodicem.Pdf.Html.Style.StyleValue.MaxPixels);
    }

    /// <summary>How wide a part of a text is.</summary>
    private static double Shaped(string text, string style, int from, int to)
    {
        var (run, scale) = (ShapingBench.Shape(text, style).Should().ContainSingle().Subject, 0d);
        scale = run.Size / run.Shaped.Run.Face.UnitsPerEm;

        return run.Shaped.Run.Glyphs.ToArray().Where(glyph => glyph.Cluster >= from && glyph.Cluster < to).Sum(static glyph => glyph.Advance) * scale;
    }

    private static double WidthIn(string body) => double.Parse(body[(body.IndexOf("width: ", StringComparison.Ordinal) is var at and >= 0 ? at + 7 : throw new ArgumentException("A body says its width."))..].Split("px")[0].Split(';')[0], CultureInfo.InvariantCulture);

    private static InlineContent ContentOf(string body) => ((BlockBox)((BlockChildren)new LayoutBench().BodyOf(body).Content.Value!).Single()).Content.Value as InlineContent ?? throw new InvalidOperationException(body);

    private static string Letters(string text) => string.Concat(text.Where(static letter => letter is not (' ' or '\t' or '\n' or '\u00AD' or '\u200B'))).Replace("STRASSE", "straße", StringComparison.Ordinal).Replace("FFI", "ﬃ", StringComparison.Ordinal);

    private static string Say(PlacedLine line) => LineBench.Say(new PlacedFragment(line.Left, LayoutUnit.Zero, line.Line)) + " " + line.Line.Next;

    private static PdfFontRegistry FontsWith(byte[] table) => new(builder => builder.AddLiberationFonts().AddFont(LayoutTables.With(Font, "GSUB", table)));

    /// <summary>Each of them is looked for in what is known of the text: an object for each would be one for each line of a document.</summary>
    [Fact]
    public void Where_the_lines_of_a_text_end_is_found_again_without_an_allocation()
    {
        using var bench = new LineBench();
        var box = new LayoutBench().Build(LayoutBench.Parse($"<!doctype html><html><body>{string.Concat(Enumerable.Repeat("some words, ", 300))}"));

        while (box is BlockBox { Content: BlockChildren children })
        {
            box = children.First();
        }

        var content = (InlineContent)((BlockBox)box!).Content.Value!;
        var finder = bench.Lines.FinderOf(content, LayoutBench.Page, bench.Boxes);
        var count = Count();
        Count();
        var before = GC.GetAllocatedBytesForCurrentThread();

        Count().Should().Be(count);

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        count.Should().BeGreaterThan(20);
        allocated.Should().BeLessThan(2_000);

        int Count()
        {
            var lines = 0;

            for (int? start = 0; start is { } place && finder.Find(place, 200, indent: 0, mayHyphenate: false) is { } end; start = end.IsLast ? null : end.Place)
            {
                lines++;
            }

            return lines;
        }
    }
}
