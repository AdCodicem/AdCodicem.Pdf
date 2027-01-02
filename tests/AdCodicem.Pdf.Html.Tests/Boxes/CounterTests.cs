using System.Diagnostics;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Rendering;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Tests.Layout;
using AdCodicem.Pdf.Html.Tests.Style;

namespace AdCodicem.Pdf.Html.Tests.Boxes;

/// <summary>Counters, the lists they number and the markers that show them, as boxes have them.</summary>
public class CounterTests
{
    /// <summary>The numbers of a contract: clauses, their paragraphs and the points of these, of three counters in one text.</summary>
    [Fact]
    public void Clauses_of_a_contract_are_numbered_through_their_levels()
    {
        const string Style = """
            <style>
            article { counter-reset: clause 6 }
            section { counter-increment: clause; counter-reset: paragraph }
            section::before { content: counter(clause) ". " }
            p { counter-increment: paragraph; counter-reset: point }
            p::before { content: counter(clause) "." counter(paragraph) " " }
            b { counter-increment: point }
            b::before { content: counter(clause) "." counter(paragraph) "." counter(point, lower-alpha) " " }
            </style>
            """;

        LinesOf(Style + "<article><section>Term<p>One</p><p>Two <b>first</b> <b>second</b></p></section><section>Price<p>Three</p></section></article>")
            .Should().Equal("7. Term", "7.1 One", "7.2 Two 7.2.a first 7.2.b second", "8. Price", "8.1 Three");
    }

    [Theory]
    [InlineData("<i class='inc'></i><i class='say'></i>", "1")]
    [InlineData("<i class='say'></i><i class='inc say'></i>", "0 1")]
    [InlineData("<b><i class='inc'></i></b><i class='say'></i>", "0")]
    [InlineData("<i class='inc'></i><b><i class='inc'></i></b><i class='say'></i>", "2")]
    [InlineData("<b style='counter-reset: c 5'><i class='say'></i><b style='counter-reset: c 7'><i class='all'></i></b><i class='all'></i></b>", "5 5-7 5-7")]
    [InlineData("<i style='counter-reset: c 5'></i><i style='counter-reset: c 7'></i><i class='all'></i>", "7")]
    [InlineData("<b style='counter-reset: c 5'><i style='counter-reset: c 6'></i><i class='all'></i></b><i class='all'></i>", "5-6 5")]
    [InlineData("<i class='all' style='counter-reset: c 1 c 2; counter-increment: c 3 c 4; counter-set: d 1'></i>", "9")]
    [InlineData("<i class='say' style='counter-set: c 3; counter-increment: c; counter-reset: c 8'></i>", "3")]
    [InlineData("<i class='say' style='counter-set: c 3'></i>", "3")]
    [InlineData("<i style='display: none; counter-increment: c'></i><i class='say'></i>", "0")]
    [InlineData("<i style='display: contents; counter-reset: c 4'><i class='inc'></i></i><i class='say'></i>", "1")]
    [InlineData("<b style='counter-reset: c'><i style='display: contents'><i class='inc'></i><i style='counter-reset: c 9'></i></i><i class='all'></i></b>", "1-9")]
    [InlineData("<i class='inc'></i><i style='counter-increment: C'></i><i class='say'></i>", "1")]
    [InlineData("<i style='counter-reset: c 2147483647'></i><i class='inc say'></i><i class='say' style='counter-increment: c -2147483648'></i><i class='say' style='counter-increment: c -2147483648'></i>", "2147483647 -1 -2147483648")]
    [InlineData("<img style='counter-increment: c'><br style='counter-increment: c'><i class='say'></i>", "2")]
    [InlineData("<i data-before='counter-increment: c 2'></i><i data-before='counter-increment: c 3; content: \"\"'></i><i class='say'></i>", "0")]
    [InlineData("<b data-before='counter-increment: c 3; content: counter(c); display: contents'></b>", "0")]
    [InlineData("<b data-before='counter-increment: c 3; content: \"\"' data-after='content: counter(c)'></b>", "3")]
    [InlineData("<b data-before='counter-reset: c 3; content: \"\"' data-after='counter-reset: c 4; content: counters(c, \"-\")'></b>", "4")]
    public void A_counter_is_of_what_comes_after_it_in_its_parent(string body, string expected)
    {
        const string Style = "<style>.inc { counter-increment: c } .say::before { content: counter(c) ' ' } .all::before { content: counters(c, '-') ' ' }</style>";

        string.Concat(LinesOf($"{Style}<p>{body}</p>")).Replace("\uFFFC\n", "", StringComparison.Ordinal).Trim().Should().Be(expected);
    }

    [Theory]
    [InlineData("counter(c)", "4")]
    [InlineData("counter(c, upper-roman)", "IV")]
    [InlineData("counter(c, UPPER-ROMAN)", "IV")]
    [InlineData("counter(c, none)", "")]
    [InlineData("counter(c, nothing-of-that-name)", "4")]
    [InlineData("counter(c, symbols('*'))", "****")]
    [InlineData("counter(c, mine)", "<4>")]
    [InlineData("counters(c, '.')", "2.4")]
    [InlineData("counters(c, '.', lower-alpha)", "b.d")]
    [InlineData("counters(c, '', lower-alpha)", "bd")]
    [InlineData("counters(c, '.', none)", "")]
    [InlineData("'[' counter(c) '|' counter(d) ']'", "[4|0]")]
    public void A_counter_is_written_by_the_style_asked_for(string content, string expected) =>
        string.Concat(LinesOf($"<style>@counter-style mine {{ system: additive; additive-symbols: 1 x; range: 1 1 }} @counter-style mine {{ system: numeric; symbols: '0' '1' '2' '3' '<4>'; prefix: 'no'; suffix: 'no' }}</style><div style='counter-reset: c 2'><p style='counter-reset: c 4' data-before=\"content: {content}\"></p></div>"))
            .Should().Be(expected);

    [Theory]
    [InlineData("<ol><li>a<li>b</ol>", "[ol[li<\"1. \">[\"a\"] li<\"2. \">[\"b\"]]]")]
    [InlineData("<ol start=3><li>a<li value=9>b<li>c</ol>", "[ol[li<\"3. \">[\"a\"] li<\"9. \">[\"b\"] li<\"10. \">[\"c\"]]]")]
    [InlineData("<ol type=a><li>a<ol type=i><li>b<li>c</ol><li>d</ol>", "[ol[li<\"a. \">[()[\"a\"] ol[li<\"i. \">[\"b\"] li<\"ii. \">[\"c\"]]] li<\"b. \">[\"d\"]]]")]
    [InlineData("<ul><li>a<ul><li>b</ul></ul>", "[ul[li<\"• \">[()[\"a\"] ul[li<\"◦ \">[\"b\"]]]]]")]
    [InlineData("<ul style='list-style-position: inside'><li>a<li><p>b</p></ul>", "[ul[li[li::marker(\"• \")\"a\"] li[()[li::marker(\"• \")] p[\"b\"]]]]")]
    [InlineData("<ul style='list-style-position: inside'><li>\n <b>a</b> b</ul>", "[ul[li[li::marker(\"• \")b(\"a\")\" b\"]]]")]
    [InlineData("<ul style='list-style: inside \"-\"'><li>\n a</ul>", "[ul[li[li::marker(\"-\")\" a\"]]]")]
    [InlineData("<ul style='list-style-position: inside'><li>\n \u200Ba</ul>", "[ul[li[li::marker(\"• \")\"\u200Ba\"]]]")]
    [InlineData("<ul style='list-style-position: inside'><li>\n<wbr>a</ul>", "[ul[li[li::marker(\"• \")\"\u200B\"\"a\"]]]")]
    [InlineData("<ul style='list-style-position: inside'><li style='white-space: pre-line'>\na</ul>", "[ul[li[li::marker(\"• \")\"\\na\"]]]")]
    [InlineData("<ul style='list-style-position: inside'><li style='white-space: pre-line'><p>x</p>a <b>\nq</b></ul>", "[ul[li[()[li::marker(\"• \")] p[\"x\"] ()[\"a\"b(\"\\nq\")]]]]")]
    [InlineData("<ul style='list-style: inside \"\"'><li> a</ul>", "[ul[li[li::marker()\"a\"]]]")]
    [InlineData("<ul style='list-style-position: inside'><li data-marker='content: \"x\"'>\n a</ul>", "[ul[li[li::marker(\"x\")\" a\"]]]")]
    [InlineData("<ul style='list-style-type: none'><li>a</ul>", "[ul[li[\"a\"]]]")]
    [InlineData("<ul style='list-style: none inside'><li>a</ul>", "[ul[li[\"a\"]]]")]
    [InlineData("<ul style='list-style-type: \"- \"'><li>a</ul>", "[ul[li<\"- \">[\"a\"]]]")]
    [InlineData("<ul style='list-style-type: \"\"'><li>a</ul>", "[ul[li[\"a\"]]]")]
    [InlineData("<ul style='list-style-type: symbols(\"x\")'><li>a<li>b</ul>", "[ul[li<\"x \">[\"a\"] li<\"xx \">[\"b\"]]]")]
    [InlineData("<ul><li data-marker='content: \"(\" counter(list-item) \")\"'>a</ul>", "[ul[li<\"(1)\">[\"a\"]]]")]
    [InlineData("<ul style='list-style-type: none'><li data-marker='content: \"x\"'>a</ul>", "[ul[li<\"x\">[\"a\"]]]")]
    [InlineData("<ul><li data-marker='content: none'>a</ul>", "[ul[li[\"a\"]]]")]
    [InlineData("<ol><li data-marker='counter-increment: list-item 4'>a<li>b</ol>", "[ol[li<\"5. \">[\"a\"] li<\"6. \">[\"b\"]]]")]
    [InlineData("<ol><li style='counter-increment: list-item 2'>a<li style='counter-increment: other'>b</ol>", "[ol[li<\"2. \">[\"a\"] li<\"3. \">[\"b\"]]]")]
    [InlineData("<ol><div>a</div><li>b</ol>", "[ol[div[\"a\"] li<\"1. \">[\"b\"]]]")]
    [InlineData("<p data-before='content: \"a\"; display: list-item'>b</p>", "[p[p::before<\"• \">[\"a\"] ()[\"b\"]]]")]
    [InlineData("<p data-after='content: \"a\"; display: list-item; list-style: decimal inside'>b</p>", "[p[()[\"b\"] p::after[p::after::marker(\"1. \")\"a\"]]]")]
    [InlineData("<p data-before='content: \"a\"; display: list-item' data-part-marker='content: \"z\"'>b</p>", "[p[p::before<\"z\">[\"a\"] ()[\"b\"]]]")]
    public void A_list_item_has_the_marker_its_style_asks_for(string body, string expected) => BoxTree.Write(new LayoutBench().BodyOf(body).Content).Should().Be(expected);

    /// <summary>What the style of a list item's marker does not say is that of the list item.</summary>
    [Fact]
    public void A_marker_has_a_style_of_its_own()
    {
        var item = (BlockBox)((BlockChildren)((BlockBox)((BlockChildren)new LayoutBench().BodyOf("<ul style='font-size: 30px'><li data-marker='font-size: 10px'>a<li>b</ul>").Content.Value!).Single()).Content.Value!).First();

        item.Marker!.Style.Font.FontSize.Should().Be(10);
        item.Marker.Source.Should().Be(item.Source with { Part = CssPseudoElement.Marker });
        item.Marker.Kind.Should().Be(BlockKind.Root);
    }

    [Theory]
    [InlineData("en", "“‘’”")]
    [InlineData("", "“‘’”")]
    [InlineData("fr", "««»»")]
    [InlineData("fr-CA", "«”“»")]
    [InlineData("FR-be-x-private", "««»»")]
    [InlineData("frx", "“‘’”")]
    [InlineData("de-Latn-DE", "„‚‘“")]
    [InlineData("zh", "“‘’”")]
    [InlineData("zh-TW", "「『』」")]
    [InlineData("zh-Hant-HK", "「『』」")]
    [InlineData("el-polyton", "«‘’»")]
    [InlineData("el-polytonic", "«“”»")]
    [InlineData("-", "“‘’”")]
    public void Quotes_are_those_of_the_language(string language, string expected) => string.Concat(LinesOf($"<p lang='{language}'><q><q></q></q></p>")).Should().Be(expected);

    /// <summary>A document can name a language as long as itself, for each quote.</summary>
    [Fact]
    public void A_long_language_is_looked_at_no_further_than_the_longest_there_is()
    {
        var language = string.Concat(Enumerable.Repeat("x-", 1_000_000));
        var clock = Stopwatch.StartNew();

        for (var times = 0; times < 5000; times++)
        {
            UsualQuotes.Of(language).Should().Be("“”‘’");
        }

        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5));
    }

    /// <summary>It is the one around that quotes, in its own language, whatever that of what it quotes is.</summary>
    [Fact]
    public void Quotes_are_those_of_the_language_around() => string.Concat(LinesOf("<p lang=en><q lang=fr>a <q lang=de>b</q></q></p>")).Should().Be("“a «b»”");

    [Theory]
    [InlineData("counter(page)", "<counter(page)>")]
    [InlineData("'Page ' counter(page, lower-roman) ' of ' counter(pages)", "\"Page \"<counter(page, lower-roman)>\" of \"<counter(pages)>")]
    [InlineData("counters(pages, '.')", "<counters(pages, \".\")>")]
    public void A_counter_of_the_pages_has_a_place_kept(string content, string expected)
    {
        var body = new LayoutBench().BodyOf($"<p data-before=\"content: {content}; width: 50px; margin: 5px; display: block\"></p>");

        BoxTree.Write(body.Content).Should().Be($"[p[p::before[{expected}]]]");
        LayoutBench.LayOut(body).Fragment.Height.Pixels.Should().Be(20, "the box that keeps it has none of the margins around it");
    }

    /// <summary>A list in a list, as deep as they go, each item of which says the numbers of all the lists it is in.</summary>
    [Fact]
    public void Numbers_of_lists_as_deep_as_a_document_are_held_to_its_length()
    {
        const int Depth = 20_000;
        var bench = new LayoutBench(new PdfRenderOptions { Limits = new PdfRenderLimits { MaxDocumentLength = 1_000_000 } });
        const string Style = "<style>b { display: block; counter-reset: c } b::before { content: counters(c, '.') }</style>";

        // A parser of HTML is not asked for it: it has its own ways with depth.
        var root = LayoutBench.Parse(Style + "<p>");
        var inner = root.QuerySelector("p")!;

        for (var level = 0; level < Depth; level++)
        {
            inner = (AngleSharp.Dom.IElement)inner.AppendChild(root.Owner!.CreateElement("b"));
        }

        bench.Build(root).Should().NotBeNull();
        bench.Limits.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitDocumentLength);
        bench.Limits[0].Message.Should().Be("The text and the counters that stylesheets add come to more than 1000000 characters: what goes past is left out. PdfRenderLimits.MaxDocumentLength sets the limit.");
    }

    /// <summary>Each of the numbers that one <c>counters()</c> writes may be asked of a long row of styles: past the limit none is.</summary>
    [Fact]
    public void Numbers_of_lists_one_in_the_other_are_not_looked_for_past_the_limit()
    {
        var styles = string.Concat(Enumerable.Range(0, 20_000).Select(index => $"@counter-style a{index} {{ symbols: x; range: 9 9; fallback: a{index + 1} }}"));
        var bench = new LayoutBench(new PdfRenderOptions { Limits = new PdfRenderLimits { MaxDocumentLength = 1_000_000 } });
        var root = LayoutBench.Parse($"<style>{styles} b {{ counter-reset: c }} i::before {{ content: counters(c, '', a0) }}</style><p>");
        var inner = root.QuerySelector("p")!;

        for (var level = 0; level < 10_000; level++)
        {
            inner = (AngleSharp.Dom.IElement)inner.AppendChild(root.Owner!.CreateElement("b"));
        }

        inner.AppendChild(root.Owner!.CreateElement("i"));
        var clock = Stopwatch.StartNew();
        bench.Build(root);

        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(6));
        bench.Limits.Should().ContainSingle();
    }

    /// <summary>A rule can have each element change as many counters as it has names.</summary>
    [Theory]
    [InlineData("counter-increment")]
    [InlineData("counter-reset")]
    [InlineData("counter-set")]
    public void Changes_of_counters_are_held_to_the_length_of_a_document(string property)
    {
        var names = string.Join(' ', Enumerable.Range(0, 10_000).Select(index => $"c{index}"));
        var bench = new LayoutBench();
        var clock = Stopwatch.StartNew();

        bench.BodyOf($"<style>p {{ {property}: {names} }} i {{ counter-increment: list-item }} i::before {{ content: 'x' }}</style><div>{string.Concat(Enumerable.Repeat("<p>", 500))}<i></i></div>");

        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(30));
        bench.Limits.Should().ContainSingle().Which.Count.Should().Be(1);
    }

    [Fact]
    public void A_million_increments_are_within_the_length_of_a_document()
    {
        var names = string.Join(' ', Enumerable.Range(0, 1000).Select(_ => "c"));
        var bench = new LayoutBench();
        var body = bench.BodyOf($"<style>p {{ counter-increment: {names} }} i::before {{ content: counter(c) }}</style><div style='counter-reset: c'>{string.Concat(Enumerable.Repeat("<p></p>", 1000))}<i></i></div>");

        BoxTree.Write(((BlockChildren)((BlockBox)((BlockChildren)body.Content.Value!).Last()).Content.Value!).Last()).Should().Be("()[i(i::before(\"1000000\"))]");
        bench.Limits.Should().BeEmpty();
    }

    /// <summary>The name of a counter is read for each element, and may be as long as a stylesheet: that counts too. So do the styles a number is asked of.</summary>
    [Fact]
    public void Long_names_and_long_rows_of_styles_are_counted()
    {
        LimitsOf($"p {{ counter-increment: {new string('c', 16_000)} }}", 100).Should().Be(1);
        LimitsOf("p { counter-increment: c }", 100).Should().Be(0);
        LimitsOf($"p::before {{ content: attr({new string('c', 16_000)}) }}", 100).Should().Be(1);
        LimitsOf(string.Concat(Enumerable.Range(0, 1000).Select(index => $"@counter-style a{index} {{ symbols: x; range: 9 9; fallback: a{index + 1} }}")) + "p::before { content: counter(c, a0) }", 100).Should().Be(1);
        LimitsOf("@counter-style a0 { symbols: x; range: 9 9 } p::before { content: counter(c, a0) }", 100).Should().Be(0);

        static int LimitsOf(string style, int count)
        {
            var bench = new LayoutBench(new PdfRenderOptions { Limits = new PdfRenderLimits { MaxDocumentLength = 90_000 } });
            bench.BodyOf($"<style>{style}</style><div>{string.Concat(Enumerable.Repeat("<p></p>", count))}</div>");

            return bench.Limits.Count;
        }
    }

    /// <summary>A rule of a million items is asked for by each element: past the limit none is looked at.</summary>
    [Theory]
    [InlineData("''")]
    [InlineData("open-quote")]
    [InlineData("attr(x)")]
    [InlineData("counter(x)")]
    public void Nothing_is_looked_at_past_the_limit(string item)
    {
        var findings = new RenderFindings(1);
        var options = new PdfRenderOptions { Limits = new PdfRenderLimits { MaxDocumentLength = 1_000_000 } };
        var generated = new GeneratedContent(new LayoutBench(), new CounterStyles([]), new LimitGuard(options, findings), _ => new HtmlLocation("test", 1, 1), new CounterScopes());
        var style = new StyleBench().Resolve($"content: {string.Concat(Enumerable.Repeat(item + " ", 200_000))}");
        var source = new BoxSource(LayoutBench.Parse("<p>"), "en");
        var lines = new InlineContentBuilder();
        var clock = Stopwatch.StartNew();

        for (var times = 0; times < 20_000; times++)
        {
            generated.Write(style, source, "en", 0, lines);
        }

        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5));
        findings.ToReport().Findings.Should().ContainSingle();
    }

    [Theory]
    [InlineData("attr(title,)", "T")]
    [InlineData("attr(title, 'z')", "T")]
    [InlineData("attr(other,)", "")]
    [InlineData("attr(other, 'z')", "z")]
    public void An_attribute_is_written_or_what_is_said_for_it(string content, string expected) =>
        string.Concat(LinesOf($"<p title=T data-before=\"content: {content}\"></p>")).Should().Be(expected);

    [Theory]
    [InlineData("\"\"")]
    [InlineData("counter(d, none)")]
    public void A_counter_of_the_marker_of_a_part_ends_with_that_part(string content) =>
        string.Concat(LinesOf($"<p data-before='content: {content}; display: list-item' data-part-marker='counter-reset: c 5; content: counter(c)'><b data-before='content: counter(c)'></b></p>"))
            .Should().Be("0");

    [Theory]
    [InlineData("<p style='counter-reset: a'>", 72, 73)]
    [InlineData("<p style='counter-increment: a'>", 72, 73)]
    [InlineData("<div style='counter-reset: a'><p style='counter-increment: a'></div>", 80, 81)]
    [InlineData("<div style='counter-reset: a'><p style='counter-set: a 1'></div>", 80, 81)]
    [InlineData("<p style='display: list-item; list-style: none'>", 72, 73)]
    [InlineData("<p data-before='content: counter(page)'>", 1, 2)]
    [InlineData("<p data-before='content: attr(a)'>", 9, 10)]
    [InlineData("<p data-before='content: counter(a)'>", 75, 76)]
    [InlineData("<p data-before='content: counters(a, \"\")'>", 76, 77)]
    [InlineData("<div style='counter-reset: a'><p style='counter-reset: a' data-before='content: counters(a, \"--\")'></div>", 163, 164)]
    public void Each_change_and_each_counter_written_counts(string body, int length, int enough)
    {
        Limits(length).Should().ContainSingle();
        Limits(enough).Should().BeEmpty();

        IReadOnlyList<PdfRenderFinding> Limits(int most)
        {
            var bench = new LayoutBench(new PdfRenderOptions { Limits = new PdfRenderLimits { MaxDocumentLength = most } });
            bench.BodyOf(body);

            return bench.Limits;
        }
    }

    /// <summary>Gives the lines of a body, one for each block that has any, their markers left aside.</summary>
    private static List<string> LinesOf(string body)
    {
        List<string> lines = [];
        Gather(((BlockChildren)((BlockBox)new LayoutBench().Build(LayoutBench.Parse(LayoutBench.Start + body))!).Content.Value!).Single());

        return lines;

        void Gather(Box box)
        {
            switch (((BlockBox)box).Content)
            {
                case InlineContent content:
                    if (content.Text.Trim() is { Length: > 0 } text)
                    {
                        lines.Add(text);
                    }

                    break;
                case BlockChildren children:
                    foreach (var child in children)
                    {
                        Gather(child);
                    }

                    break;
                case null:
                    break;
            }
        }
    }
}
