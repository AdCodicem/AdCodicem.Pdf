using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Tests.Layout;
using AdCodicem.Pdf.Html.Text;

namespace AdCodicem.Pdf.Html.Tests.Text.Lines;

/// <summary>What a line read both ways shows, from left to right: capitals stand for the letters of Hebrew, from alef on, which Unicode's own examples do too.</summary>
public sealed class BidiInlineTests
{
    private const string Cut = "overflow: hidden; white-space: nowrap; text-overflow: ellipsis";

    /// <summary>What goes is at the end of the line, whatever it is in the text: what Chromium 159 draws.</summary>
    [Theory]
    [InlineData("<div dir=rtl style='width: 60px; @'>ABC DEF GHI JLM OQR</div>", "…ED CBA")]
    [InlineData("<div style='width: 60px; @'>ABC DEF GHI JLM OQR</div>", "RQO ML…")]
    [InlineData("<div style='width: 60px; @'>ab ABC DEF GHI JLM OQR</div>", "ab RQO…")]
    [InlineData("<div dir=rtl style='width: 60px; @'>one two three four</div>", "…e four")]
    [InlineData("<div dir=rtl style='width: 60px; @'>AB one two three four</div>", "…our BA")]
    [InlineData("<div dir=rtl style='width: 60px; @'>AB <b style='padding: 0 5px 0 9px'>one</b> <i>DEF GHI</i> two three four</div>", "…ne BA")]
    [InlineData("<div dir=rtl style='width: 60px; text-indent: 8px; @'>ABC DEF GHI JLM OQR</div>", "…D CBA")]
    [InlineData("<div dir=rtl style='width: 10px; @'>AB one</div>", "…A")]
    [InlineData("<div dir=rtl style='width: 10px; @'><img style='width: 20px'>AB</div>", "…")]
    [InlineData("<div dir=rtl style='width: 60px; @'>ABC DEF</div>", "FED CBA")]
    [InlineData("<div dir=rtl style='width: 40px; @'>one two thre\u0301\u0323e</div>", "…ree")]
    [InlineData("<div dir=rtl style='width: 10px; @; text-overflow: \".\"'>w\u0301i</div>", ".i")]
    [InlineData("<div style='width: 10px; @'>w<b style='font-size: 20px'>\u0301</b>x A</div>", "w…")]
    [InlineData("<div dir=rtl style='width: 10px; @'>xw<b style='font-size: 20px'>\u0301</b></div>", "…")]
    public void What_there_is_no_room_for_goes_from_the_end_of_the_line(string body, string shown) => Shown(body.Replace("@", Cut, StringComparison.Ordinal)).Should().Be(shown);

    /// <summary>A box that is cut has nothing around it where it goes on.</summary>
    [Theory]
    [InlineData("rtl", "… 3.59, a 19.59 40.41, n 19.59, e 27.59,   34.69, B 38.69, A 46.4")]
    [InlineData("ltr", "a 0 39.31, B 2, A 9.71,   19.31, o 23.31, n 31.31, … 39.31")]
    public void A_box_that_goes_on_past_what_is_shown_is_open_there(string direction, string places) =>
        Places($"<div dir={direction} style='width: 60px; {Cut}'><span id=a style='border: solid; border-width: 0 4px 0 2px'>AB one DEF GHI two</span></div>").Should().Be(places);

    /// <summary>What is around the end of a box takes room as well: where there is none, the box goes on past the end.</summary>
    [Theory]
    [InlineData("<div style='width: 60px; @'>abc <b id=a>d</b> ghi jkl A</div>", "a b c   a d …", 60)]
    [InlineData("<div dir=rtl style='width: 60px; @'>ABC <b id=a><i>D</i></b> ABCD ABCD</div>", "… a D   C B A", 0)]
    [InlineData("<div style='width: 75px; @'>abc <b id=a>d</b> ghi jkl A</div>", "a b c   a d   …", 75)]
    [InlineData("<div style='width: 60px; @'>abc <b id=a>d</b><i style='margin-left: -30px'>x</i>ghi ghi A</div>", "a b c   a d …", 60)]
    [InlineData("<div dir=rtl style='width: 12px; @'><a></a>ABC</div>", "… A", -20)]
    [InlineData("<div style='width: 60px; @'><span style='box-decoration-break: clone; padding: 0 9px'>x<br>abcd ghi jkl A</span></div>", "a b c d   …", 60)]
    [InlineData("<div dir=rtl style='width: 60px; @'><span style='box-decoration-break: clone; padding: 0 9px'>A<br>ABCD ABCD</span></div>", "…   D C B A", 0)]
    public void The_end_of_a_box_goes_where_it_has_no_room(string body, string shown, double edge)
    {
        var letters = LettersIn(body.Replace("@", Cut, StringComparison.Ordinal).Replace("id=a>", "id=a style='border: solid; border-width: 0 9px; font-weight: inherit'>", StringComparison.Ordinal)).Last();
        string.Join(' ', letters.Select(static one => one.Name)).Should().Be(shown);
        var mark = letters.Single(static one => one.Name == "…").Left;
        (edge > 0 ? mark + 16 <= edge : mark >= edge).Should().BeTrue($"the mark is at {mark}");
    }

    /// <summary>A box that has what is around it on each line has it on one that is cut, before what is written at the end.</summary>
    [Theory]
    [InlineData("<div style='width: 60px; @'><span id=a style='box-decoration-break: clone; padding: 0 9px'>x<br>abcd ghi jkl A<br>y</span></div>", "a 0 40.2, a 9, b 16.1, c 24.1, … 40.2")]
    [InlineData("<div dir=rtl style='width: 60px; @'><span id=a style='box-decoration-break: clone; padding: 0 9px'>A<br>ABCD ABCD<br>y</span></div>", "a 19.41 40.59, C 28.41, B 33.69, A 41.4, … 3.41")]
    [InlineData("<div style='width: 90px; overflow: hidden; line-clamp: 2'><span style='box-decoration-break: clone; padding: 0 9px'>A<br>abc <b id=a style='border: solid; border-width: 0 9px; font-weight: inherit'>d</b><br>y</span></div>", "a 9, b 16.1, c 24.1,   31.2, a 35.2 26, d 44.2, … 70.2")]
    public void A_box_drawn_whole_on_each_line_is_on_one_that_is_cut(string body, string places) =>
        PlacesOf(LettersIn(body.Replace("@", Cut, StringComparison.Ordinal)).ElementAt(1)).Should().Be(places);

    /// <summary>The hyphen is after the letters of its line, as they are read.</summary>
    [Theory]
    [InlineData("<div dir=rtl style='width: 30px'>DEF&shy;GHI</div>", "-FED|IHG")]
    [InlineData("<div style='width: 30px'>DEF&shy;GHI</div>", "-FED|IHG")]
    [InlineData("<div dir=rtl style='width: 30px'>one&shy;two</div>", "one-|two")]
    [InlineData("<div dir=rtl style='width: 30px; hyphenate-character: \"+x\"'>DEF&shy;GHI</div>", "--FED|IHG")]
    public void A_hyphen_is_where_the_word_goes_on(string body, string shown) => Shown(body).Should().Be(shown);

    /// <summary>A line is read one way or the other as the paragraph it is in, whatever the lines before.</summary>
    [Theory]
    [InlineData("<div style='width: 40px; unicode-bidi: plaintext'>ABC d<br>abc D<br><br>1</div>", "d CBA|abc D||1")]
    [InlineData("<pre style='unicode-bidi: bidi-override'>AB\n\nAB</pre>", "AB||AB")]
    [InlineData("<div><bdo dir=rtl>ab<br>cd</bdo>ef</div>", "ba|dcef")]
    [InlineData("<div><bdo dir=rtl>ab<br><br>cd</bdo></div>", "ba||dc")]
    [InlineData("<div style='white-space: pre'><bdo dir=rtl>ab  </bdo></div>", "ba  ")]
    [InlineData("<div style='white-space: pre'><bdo dir=rtl>ab  </bdo>c</div>", "  bac")]
    [InlineData("<div style='white-space: pre; unicode-bidi: plaintext'>abc AB<bdi>CD\nEF</bdi>GHIJKL</div>", "abc BADC|LKJIHGFE")]
    [InlineData("<div>A<bdi>abc<br><span id=s style='padding-left: 20px'></span></bdi>ABC</div>", "Aabc|CBAs")]
    [InlineData("<div style='width: 22px; overflow-wrap: anywhere; overflow: hidden; line-clamp: 2; font: 4px \"Liberation Sans\"'>A<br><span style='font-size: 40px'>y.y.</span></div>", "A|y…")]
    [InlineData("<div>x <bdi>D</bdi> y<br>AB<b>CD</b>EF</div>", "x D y|FEDCBA")]
    [InlineData("<div><bdi><p>A 1</p></bdi></div>", "1 A")]
    [InlineData("<div>B <span style='unicode-bidi: plaintext; direction: rtl'>one 1</span> 2 C</div>", "C 2 one 1 B")]
    public void Boxes_are_open_in_each_paragraph_they_are_over(string body, string shown) => Shown(body).Should().Be(shown);

    /// <summary>An isolate parts what is in it from what is around it, as no style does (CSS Text 3, section 7.3): the letters of Arabic that join others do not across it.</summary>
    [Fact]
    public void Letters_do_not_join_across_an_isolate()
    {
        static List<int> GlyphsIn(string body)
        {
            var glyphs = new List<int>();
            using var bench = new LineBench();
            Gather(bench.LinesIn($"<div dir=rtl style='font: 16px \"Noto Sans Arabic\"'>{body}</div>").Single(), glyphs);

            return glyphs;
        }

        static void Gather(PlacedFragment placed, List<int> glyphs)
        {
            glyphs.AddRange(placed.Fragment is TextFragment { Run: var run } ? ShapingBench.Ids(run) : []);

            foreach (var child in placed.Fragment.Children)
            {
                Gather(child, glyphs);
            }
        }

        var (alone, joined) = (GlyphsIn("\u0628").Single(), GlyphsIn("\u0628\u0628\u0628"));

        joined.Should().HaveCount(3).And.NotContain(alone);
        GlyphsIn("\u0628<span>\u0628</span>\u0628").Should().Equal(joined);
        GlyphsIn("\u0628<span style='unicode-bidi: embed'>\u0628</span>\u0628").Should().Equal(joined);
        GlyphsIn("\u0628<bdi>\u0628</bdi>\u0628").Should().Equal(alone, alone, alone);

        // However long an isolate is: its text is shaped a part at a time.
        var medial = GlyphsIn(new string('\u0628', 4)).Skip(1).SkipLast(1).Distinct().Single();
        GlyphsIn($"<bdi>{new string('\u0628', 5_000)}</bdi>").Skip(1).SkipLast(1).Count(one => one != medial).Should().BeLessThanOrEqualTo(1);
    }

    /// <summary>A paragraph with nothing in it goes as the one before it.</summary>
    [Fact]
    public void An_empty_paragraph_goes_as_the_one_before_it()
    {
        using var bench = new LineBench();

        bench.LinesIn(Hebrew("<div style='width: 200px; white-space: pre; unicode-bidi: plaintext'>A<bdi>b</bdi>\n\nc</div>")).Select(static line => line.Left.Pixels > 0).Should().Equal(true, true, false);
    }

    /// <summary>Unicode has 125 levels: what is deeper changes nothing, and is not told.</summary>
    [Fact]
    public void Boxes_past_the_deepest_level_change_nothing()
    {
        static string Nested(int depth) => string.Concat(Enumerable.Range(0, depth).Select(static level => $"<span dir={(level % 2 == 0 ? "rtl" : "ltr")}>a")) + "A1" + string.Concat(Enumerable.Repeat("</span>", depth));

        Shown($"<div>{Nested(200)} b</div>").Where(char.IsLetterOrDigit).Should().HaveCount(203);
        Shown($"<div>{Nested(3)} b</div>").Should().Be("a1Aaa b");

        // The deepest of those that are told is, and what is in it is told no more, be that an isolate.
        Shown($"<div>{Turned("span", 125, "ab AB")}</div>").Should().Be("BA ab");
        Shown($"<div>{Turned("bdi", 125, "1<bdi dir=ltr>,</bdi>2")}</div>").Should().Be("1,2");

        static string Turned(string name, int depth, string text) =>
            string.Concat(Enumerable.Range(0, depth).Select(level => $"<{name} style='unicode-bidi: {(name == "bdi" ? "isolate" : "embed")}; direction: {(level % 2 == 0 ? "rtl" : "ltr")}'>")) + text + string.Concat(Enumerable.Repeat($"</{name}>", depth));

        // Each is ended once, as many as were started.
        foreach (var depth in (int[])[124, 125, 126, 127, 130])
        {
            Shown($"<div>{string.Concat(Enumerable.Repeat("<bdi>", depth))}x{string.Concat(Enumerable.Repeat("</bdi>", depth - 1))} <bdo dir=ltr>AB</bdo> A 1</bdi> A 1</div>").Should().Be("1 A AB x 1 A");
        }
    }

    private static string Shown(string body) => string.Join('|', LettersIn(body).Select(static line => string.Concat(line.Select(static one => one.Name))));

    /// <summary>Gives where each box that has a name and each letter is, across the one line there is.</summary>
    private static string Places(string body) => PlacesOf(LettersIn(body).Single());

    private static string PlacesOf(List<(string Name, double Left, double? Width)> letters) =>
        string.Join(", ", letters.Select(static one => FormattableString.Invariant($"{one.Name} {one.Left:0.##}") + (one.Width is { } width ? FormattableString.Invariant($" {width:0.##}") : string.Empty)));

    /// <summary>Gives the letters of each line, from left to right.</summary>
    private static IEnumerable<List<(string Name, double Left, double? Width)>> LettersIn(string body)
    {
        using var bench = new LineBench();

        foreach (var line in bench.LinesIn(Hebrew(body)))
        {
            var letters = new List<(string Name, double Left, double? Width)>();
            Gather(line, 0, letters);

            yield return letters;
        }
    }

    private static void Gather(PlacedFragment placed, double left, List<(string Name, double Left, double? Width)> letters)
    {
        left += placed.Left.Pixels;

        if (placed.Fragment is TextFragment text)
        {
            text.Run.Length.Should().BePositive();
            letters.AddRange(BidiPages.LettersOf(text.Run, hasSpaces: true).Select(one => (one.Letter switch { >= 'א' and <= 'ת' => ((char)(one.Letter - 'א' + 'A')).ToString(), '\u00AD' => "-", var other => other.ToString() }, left + one.Left, default(double?))));
        }
        else if (placed.Fragment is InlineBoxFragment { Box.Source.Element.Id: { Length: > 0 } id })
        {
            letters.Add((id, left, placed.Fragment.Width.Pixels));
        }

        foreach (var child in placed.Fragment.Children)
        {
            Gather(child, left, letters);
        }
    }

    /// <summary>Has the capitals of a body be letters of Hebrew.</summary>
    private static string Hebrew(string body) => string.Concat(body.Select(static letter => char.IsAsciiLetterUpper(letter) ? (char)('א' + letter - 'A') : letter));
}
