using System.Collections;
using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Tests.Layout;
using AdCodicem.Pdf.Html.Tests.Css;

namespace AdCodicem.Pdf.Html.Tests.Style;

/// <summary>Which rules are a page's, which of them wins, and what comes of them (CSS Paged Media 3, sections 4 to 6; CSS GCPM 3, section 3).</summary>
public sealed class PageStyleTests
{
    /// <summary>A page by its name, its number, its side, whether it is blank, and its places in its groups.</summary>
    private static PageTraits Page(string traits)
    {
        var words = traits.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        return new PageTraits(
            words.FirstOrDefault(word => word.StartsWith('@'))?[1..] ?? string.Empty,
            words.Select(word => int.TryParse(word, out var number) ? number : 0).Max(),
            words.Contains("left") ? PageSide.Left : PageSide.Right,
            words.Contains("blank"),
            [.. words.Where(word => word.Contains('=')).Select(word => word.Split('=')).Select(group => new PageGroupPlace(group[0], int.Parse(group[1], CultureInfo.InvariantCulture)))]);
    }

    [Theory]
    [InlineData("", "1", true)]
    [InlineData(":first", "1", true)]
    [InlineData(":first", "2", false)]
    [InlineData(":right", "1", true)]
    [InlineData(":right", "2 left", false)]
    [InlineData(":left", "2 left", true)]
    [InlineData(":left", "3", false)]
    [InlineData(":blank", "4 left blank", true)]
    [InlineData(":blank", "4 left", false)]
    [InlineData(":left:blank", "4 left blank", true)]
    [InlineData(":right:blank", "4 left blank", false)]
    [InlineData(":left:right", "4 left", false)]
    [InlineData("annex", "3 @annex", true)]
    [InlineData("annex", "3", false)]
    [InlineData("Annex", "3 @annex", false)]
    [InlineData("annex:first", "3 @annex", false)]
    [InlineData("annex:first", "1 @annex", true)]
    [InlineData("auto", "3", false)]
    [InlineData("AUTO", "3 @AUTO", false)]
    [InlineData(":first, annex", "3 @annex", true)]
    [InlineData(":nth(3)", "3", true)]
    [InlineData(":nth(3)", "4", false)]
    [InlineData(":nth(2n + 1)", "5", true)]
    [InlineData(":nth(2n + 1)", "6", false)]
    [InlineData(":nth(1 of annex)", "7 @annex annex=1", true)]
    [InlineData(":nth(1 of annex)", "8 @annex annex=2", false)]
    [InlineData(":nth(1 of annex)", "1", false)]
    [InlineData(":nth(1 of ANNEX)", "7 @annex annex=1", false)]
    [InlineData(":nth(1 of auto)", "7 auto=1", false)]
    [InlineData("annex:nth(2)", "8 @annex annex=2", true)]
    [InlineData("annex:nth(2)", "2 @annex annex=1", false)]
    [InlineData("annex:nth(2)", "8 annex=2", false)]
    [InlineData(":nth(2 of part)", "8 @annex annex=1 part=2", true)]
    [InlineData(":nth(2 of part)", "8 @annex part=5 part=2", true)]
    [InlineData(":nth(1 of annex):nth(8)", "8 @annex annex=1", true)]
    [InlineData(":nth(1 of annex):nth(8)", "9 @annex annex=1", false)]
    public void A_page_has_the_rules_whose_selectors_it_matches(string selector, string page, bool expected)
    {
        var bench = new PageStyleBench($"@page {selector} {{ padding-left: 7px }}");

        bench.ValueOf("padding-left", Page(page)).Should().Be(expected ? "7px" : "0px");
        bench.Findings.All.Should().BeEmpty();
    }

    /// <summary>Each of these wins over those before it, in whatever order they are written (section 4.4).</summary>
    [Fact]
    public void The_most_specific_selector_wins()
    {
        string[] selectors = ["", ":right", ":first", ":first:right", ":nth(1):first", "a", "a:right", "a:first", "a:first:right"];

        for (var weak = 0; weak < selectors.Length; weak++)
        {
            for (var strong = weak + 1; strong < selectors.Length; strong++)
            {
                var bench = new PageStyleBench($"@page {selectors[strong]} {{ padding-left: 2px }} @page {selectors[weak]} {{ padding-left: 1px }}");

                bench.ValueOf("padding-left", Page("1 @a a=1")).Should().Be("2px", "{0} is more specific than {1}", selectors[strong], selectors[weak]);
            }
        }
    }

    [Theory]
    [InlineData("@page { padding-left: 1px } @page { padding-left: 2px }", "2px")]
    [InlineData("@page { padding-left: 1px; padding-left: 2px }", "2px")]
    [InlineData("@page :nth(1) { padding-left: 1px } @page :first { padding-left: 2px }", "2px")]
    [InlineData("@page :first { padding-left: 1px } @page :nth(1) { padding-left: 2px }", "2px")]
    [InlineData("@page { padding-left: 2px !important } @page :first { padding-left: 1px }", "2px")]
    [InlineData("@page { padding-left: 2px } @layer a { @page :first { padding-left: 1px } }", "2px")]
    [InlineData("@layer a, b; @layer b { @page { padding-left: 2px } } @layer a { @page :first { padding-left: 1px } }", "2px")]
    [InlineData("@page :first { padding-left: 1px !important } @layer a { @page { padding-left: 2px !important } }", "2px")]
    [InlineData("@layer a, b; @layer a { @page { padding-left: 2px !important } } @layer b { @page :first { padding-left: 1px !important } }", "2px")]
    [InlineData("@layer a { @page { padding-left: 1px !important } @page :first { padding-left: 2px !important } }", "2px")]
    [InlineData("@layer a { @page { padding-left: 2px } } @page { padding-left: revert-layer }", "2px")]
    [InlineData("@page :first, :right { padding-left: 2px } @page :right { padding-left: 1px }", "2px")]
    [InlineData("@media print { @page { padding-left: 2px } } @media screen { @page { padding-left: 1px } }", "2px")]
    [InlineData("@supports (color: red) { @page { padding-left: 2px } }", "2px")]
    public void The_cascade_is_that_of_elements(string css, string expected)
    {
        var bench = new PageStyleBench(css);

        bench.ValueOf("padding-left").Should().Be(expected);
        bench.Findings.All.Should().BeEmpty();
    }

    /// <summary>The options are weaker than any stylesheet, their own included, and what <c>revert</c> goes back to.</summary>
    [Theory]
    [InlineData("", "20px 40px 60px 80px")]
    [InlineData("@page { margin-left: 1px }", "20px 40px 60px 1px")]
    [InlineData("@page { margin: 1px }", "1px 1px 1px 1px")]
    [InlineData("@page { margin: 1px } @page :first { margin: revert }", "20px 40px 60px 80px")]
    [InlineData("@page { margin: initial }", "0px 0px 0px 0px")]
    [InlineData("@page { margin: 10% auto }", "10% auto 10% auto")]
    public void The_margins_of_the_options_hold_until_a_rule_says_otherwise(string css, string expected)
    {
        var bench = new PageStyleBench(css, options: PdfRenderOptions.CreateBuilder().KeepMargins(15, 30, 45, 60).Build());

        string.Join(' ', bench.ValueOf("margin-top"), bench.ValueOf("margin-right"), bench.ValueOf("margin-bottom"), bench.ValueOf("margin-left")).Should().Be(expected);
    }

    /// <summary>A page inherits from the root, and the boxes of its margins from the page (section 6).</summary>
    [Fact]
    public void Inheritance_goes_from_the_root_to_the_page_and_to_the_boxes_of_its_margins()
    {
        var bench = new PageStyleBench(
            "@page { font-size: 1.5em; padding-left: 2em; padding-right: 2rem; border: 1px solid; @top-left { content: 'a'; font-size: 2em; padding-left: 1em; color: var(--c) } }",
            "font-size: 20px; color: blue; --c: lime");
        var page = bench.Of(PageStyleBench.First).Context;
        var box = bench.MarginsOf().Should().ContainSingle().Which.Style;

        page.ValueOf("font-size").Should().Be("30px");
        page.ValueOf("padding-left").Should().Be("60px");
        page.ValueOf("padding-right").Should().Be("40px");
        page.ValueOf("color").Should().Be(bench.Root.ValueOf("color"));
        box.ValueOf("font-size").Should().Be("60px");
        box.ValueOf("padding-left").Should().Be("60px");
        box.ValueOf("border-left-style").Should().Be("none");
        box.ValueOf("color").Should().Be(StyleBench.Compute("color: lime", "color"));
    }

    /// <summary>The margins are not known before those of a page are: <c>vw</c> is a hundredth of the sheet of the options there, as in browsers, and of the first page's area in its margins.</summary>
    [Fact]
    public void Shares_of_the_page_are_those_of_the_sheet_then_of_its_area()
    {
        var bench = new PageStyleBench(
            "@page { size: 400px; margin: 0; padding: 50px 10vw 50px 10vh; @top-left { content: ''; padding-left: 10vw; padding-right: 10vh } }",
            options: PdfRenderOptions.CreateBuilder().OnPagesOf(new PdfPageSize(300, 600)).Build());
        var box = bench.MarginsOf().Single().Style;

        bench.ValueOf("padding-right").Should().Be("40px");
        bench.ValueOf("padding-left").Should().Be("80px");
        box.ValueOf("padding-left").Should().Be("28px");
        box.ValueOf("padding-right").Should().Be("30px");
    }

    [Fact]
    public void A_box_is_there_where_it_has_a_content()
    {
        var bench = new PageStyleBench(
            """
            @page { @left-top { content: "a" } @top-left { content: "" } @top-center { content: none } @top-right { content: normal } @bottom-left { color: red }
                    @bottom-right-corner { content: counter(page); display: none } @right-top { content: url(a.png) } @BOTTOM-CENTER { content: "b" } }
            @page :left { @left-top { content: none } @bottom-left { content: "c" } }
            """);

        bench.MarginsOf().Select(box => box.Box).Should().Equal(
            PageMarginBox.TopLeft, PageMarginBox.RightTop, PageMarginBox.BottomRightCorner, PageMarginBox.BottomCenter, PageMarginBox.LeftTop);
        bench.MarginsOf(Page("2 left")).Select(box => box.Box).Should().Equal(
            PageMarginBox.TopLeft, PageMarginBox.RightTop, PageMarginBox.BottomRightCorner, PageMarginBox.BottomCenter, PageMarginBox.BottomLeft);
    }

    /// <summary>What a rule says of a box is as strong as the rule, whatever the order (section 4.4, the last example).</summary>
    [Fact]
    public void A_box_has_what_the_strongest_rule_of_its_page_says_of_it()
    {
        var bench = new PageStyleBench(
            """
            @page :first { @top-left { color: lime } }
            @page { @top-left { content: "a"; color: blue; padding-left: 1px; width: 1px !important } @top-left { padding-left: 2px } }
            @layer z { @page :first { @top-left { padding-left: 3px; height: 4px; width: 5px !important } } }
            """);
        var box = bench.MarginsOf().Single().Style;

        box.ValueOf("color").Should().Be(StyleBench.Compute("color: lime", "color"));
        box.ValueOf("padding-left").Should().Be("2px");
        box.ValueOf("height").Should().Be("4px");
        box.ValueOf("width").Should().Be("5px");
    }

    [Fact]
    public void A_box_has_nothing_of_the_page_before()
    {
        var bench = new PageStyleBench("@page { @top-left { content: 'a' } } @page :first { @top-left { padding-left: 1px } }");

        bench.Pages.MarginBoxesOf(PageStyleBench.First, new NoContents()).Single().Style.ValueOf("padding-left").Should().Be("1px");
        bench.Pages.MarginBoxesOf(PageStyleBench.First with { Number = 2 }, new NoContents()).Single().Style.ValueOf("padding-left").Should().Be("0px");
    }

    /// <summary>Table 2 of section 6.2, which what the page says does not change, and a rule of the box does.</summary>
    [Theory]
    [InlineData("top-left-corner", "right middle")]
    [InlineData("top-left", "left middle")]
    [InlineData("top-center", "center middle")]
    [InlineData("top-right", "right middle")]
    [InlineData("top-right-corner", "left middle")]
    [InlineData("right-top", "center top")]
    [InlineData("right-middle", "center middle")]
    [InlineData("right-bottom", "center bottom")]
    [InlineData("bottom-right-corner", "left middle")]
    [InlineData("bottom-right", "right middle")]
    [InlineData("bottom-center", "center middle")]
    [InlineData("bottom-left", "left middle")]
    [InlineData("bottom-left-corner", "right middle")]
    [InlineData("left-bottom", "center bottom")]
    [InlineData("left-middle", "center middle")]
    [InlineData("left-top", "center top")]
    public void Each_box_aligns_its_content_in_its_own_way(string box, string expected)
    {
        static string Alignment(string css) =>
            new PageStyleBench(css).MarginsOf().Single().Style is var style ? $"{style.ValueOf("text-align")} {style.ValueOf("vertical-align")}" : string.Empty;

        Alignment($"@page {{ text-align: justify; vertical-align: super; @{box} {{ content: 'a' }} }}").Should().Be(expected);
        Alignment($"@page {{ @{box} {{ content: 'a'; text-align: end; vertical-align: sub }} }}").Should().Be("end sub");
        Alignment($"@page {{ @{box} {{ content: 'a'; text-align: end; text-align: revert }} }}").Should().Be(expected);
    }

    [Theory]
    [InlineData("@page { foo: 1 }", "css.property-unsupported 1:9")]
    [InlineData("@page { margin: red }", "css.value-unsupported 1:9")]
    [InlineData("@page { size: 20% }", "css.value-unsupported 1:9")]
    [InlineData("@page { size: -1px }", "css.value-unsupported 1:9")]
    [InlineData("@page { marks: crop }", "css.value-unsupported 1:9")]
    [InlineData("@page { bleed: 6pt }", "css.value-unsupported 1:9")]
    [InlineData("@page { marks: none; bleed: auto; page-orientation: upright }", "")]
    [InlineData("@page { @top-left { foo: 1 } }", "css.property-unsupported 1:21")]
    [InlineData("@page { @top-left { size: A4 } }", "css.property-unsupported 1:21")]
    [InlineData("p { size: A4 }", "css.property-unsupported 1:5")]
    [InlineData("@page { @footnote { margin: 0 } }", "css.at-rule-unsupported 1:9")]
    [InlineData("@page { @media print { margin: 0 } }", "css.at-rule-unsupported 1:9")]
    [InlineData("@page { @top-left { @media print { margin: 0 } } }", "css.at-rule-unsupported 1:21")]
    [InlineData("@page { @top-left; }", "css.syntax-error 1:9")]
    [InlineData("@page { p { margin: 0 } }", "css.syntax-error 1:9")]
    [InlineData("@page { @top-left { p { margin: 0 } } }", "css.syntax-error 1:21")]
    [InlineData("@page;", "css.syntax-error 1:1")]
    [InlineData("@page :odd { foo: 1 }", "css.selector-unsupported 1:7")]
    [InlineData("@page > { foo: 1 }", "css.syntax-error 1:7")]
    [InlineData("@media screen { @page { foo: 1 } }", "")]
    public void What_is_not_known_is_reported_where_it_is(string css, string expected)
    {
        var bench = new PageStyleBench(css);

        string.Join(", ", bench.Findings.All.Select(finding => $"{finding.Code.Value} {finding.Line}:{finding.Column}")).Should().Be(expected);
    }

    [Fact]
    public void What_is_not_known_leaves_the_rest_of_the_rule()
    {
        var bench = new PageStyleBench("@page { foo: 1; p { color: red } @foo { a: b } padding-left: 1px; @top-left { content: 'a'; bar: 1; color: lime } padding-right: 2px }");

        bench.ValueOf("padding-left").Should().Be("1px");
        bench.ValueOf("padding-right").Should().Be("2px");
        bench.MarginsOf().Should().ContainSingle();
    }

    /// <summary>A section has the rules of the head with its own, and nothing of the former is said again.</summary>
    [Fact]
    public void A_section_has_the_rules_of_the_head_and_its_own()
    {
        var findings = new CssFindings();
        using var sheets = new CssRuleSet(new CssLayers());
        var names = new CssNames();
        Read("@page { foo: 1; padding-left: 1px; padding-right: 1px }", sheets);
        var head = new DocumentRules(names, isQuirky: false, sheets, 32, findings, TestContext.Current.CancellationToken);
        findings.All.Should().ContainSingle();
        findings.All.Clear();

        using var more = sheets.Copy();
        Read("@page { bar: 1; padding-left: 2px }", more);
        var section = head.With(more, TestContext.Current.CancellationToken);

        findings.All.Should().ContainSingle().Which.Column.Should().Be(9);
        head.Pages.Count.Should().Be(1);
        section.Pages.Count.Should().Be(2);

        void Read(string css, CssRuleSet rules)
        {
            var tree = CssParser.ParseStylesheet(css, new CssSource("sheet"), findings);
            rules.Keep(tree);
            var reader = new CssRuleReader(tree, CssRules.Conditions, rules.Layers.None, rules, findings);

            while (reader.ReadOn(TestContext.Current.CancellationToken) is not null)
            {
            }
        }
    }

    [Fact]
    public void Pages_with_the_same_rules_share_one_style()
    {
        var bench = new PageStyleBench("@page :left { padding-left: 1px; @top-left { content: 'a' } } @page { @top-right { content: 'b' } }");

        bench.Of(Page("2 left")).Should().BeSameAs(bench.Of(Page("4 left")));
        bench.Of(Page("2 left")).Context.Should().NotBeSameAs(bench.Of(Page("3")).Context);
    }

    /// <summary>A length may lack its unit in quirks mode alone, in the page and in the boxes of its margins alike.</summary>
    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 2)]
    public void Quirks_are_those_of_the_document(bool isQuirky, int findings)
    {
        var report = new CssFindings();
        using var sheets = Sheets("@page { padding-left: 7; @top-left { padding-left: 7 } }", report);

        PageRuleTable.Read(sheets, isQuirky, report, known: 0, TestContext.Current.CancellationToken);

        report.All.Should().HaveCount(findings);
    }

    [Fact]
    public void Reading_rules_is_canceled()
    {
        var report = new CssFindings();
        using var sheets = Sheets("@page { margin: 0 }", report);

        var read = () => PageRuleTable.Read(sheets, isQuirky: false, report, known: 0, new CancellationToken(canceled: true));

        read.Should().Throw<OperationCanceledException>();
    }

    private static CssRuleSet Sheets(string css, CssFindings findings)
    {
        var sheets = new CssRuleSet(new CssLayers());
        var tree = CssParser.ParseStylesheet(css, new CssSource("sheet"), findings);
        sheets.Keep(tree);
        var reader = new CssRuleReader(tree, CssRules.Conditions, sheets.Layers.None, sheets, findings);

        while (reader.ReadOn(TestContext.Current.CancellationToken) is not null)
        {
        }

        sheets.Layers.Rank();

        return sheets;
    }

    /// <summary>A stylesheet may be of rules that are no page's, or of one rule with a million selectors.</summary>
    [Theory]
    [InlineData("@page > { margin: 0 }")]
    [InlineData("@page { foo: 1 }")]
    public void Reading_rules_is_canceled_at_each_rule_and_each_selector(string css)
    {
        using var source = new CancellationTokenSource();
        using var sheets = Sheets($"{css} p {{ color: red }}", new CssFindings());
        // One that is read is canceled while it is, and one that is not, before.
        if (css.Contains('>', StringComparison.Ordinal))
        {
            source.Cancel();
        }

        var read = () => PageRuleTable.Read(sheets, isQuirky: false, new CancelingReport(source), known: 0, source.Token);

        read.Should().Throw<OperationCanceledException>();
    }

    [Fact]
    public void A_page_knows_where_its_strongest_rule_is()
    {
        var bench = new PageStyleBench("@page :first { margin: 0 }\n@page { margin: 1px }\n@page :right:first { @top-left { content: 'a' } }");

        bench.Of(Page("1")).Place!.Value.Line.Should().Be(1);
        bench.Of(Page("2")).Place!.Value.Line.Should().Be(2);
        new PageStyleBench("@page { @top-left { content: 'a' } }").Of(Page("1")).Place.Should().BeNull();
    }

    /// <summary>What pages take is bounded in all, as what elements do: a document of many pages has as many to match with each rule.</summary>
    [Fact]
    public void Pages_past_the_limit_have_no_rule()
    {
        var css = "@page b { padding-right: 1px }\n" + string.Concat(Enumerable.Range(0, 100).Select(index => $"@page :nth({index + 2} of a) {{ padding-left: 1px }}\n"));
        var bench = Limited(css, 607);

        // Each page takes 302 steps, three for each of the 100 selectors that ask for a place in its group and one for the other, and one for what it declares.
        bench.ValueOf("padding-right", Page("1 @b a=1")).Should().Be("1px");
        bench.ValueOf("padding-right", Page("2 @b a=1")).Should().Be("1px");
        bench.Findings.All.Should().BeEmpty();
        bench.ValueOf("padding-right", Page("3 @b a=1")).Should().Be("0px");
        bench.ValueOf("padding-right", Page("4 @b a=1")).Should().Be("0px");

        bench.Findings.All.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitSelectorCost);
    }

    /// <summary>A page has all of its rules or none: with the strongest alone, or the weakest, it would be one that no stylesheet asks for.</summary>
    [Theory]
    [InlineData(3, "0px 0px", 1)]
    [InlineData(4, "1px 2px", 0)]
    public void A_page_at_the_limit_has_all_its_rules_or_none(int limit, string expected, int findings)
    {
        var bench = Limited("@page { padding-left: 1px } @page { padding-right: 2px }", limit);
        var style = bench.Of(PageStyleBench.First).Context;

        $"{style.ValueOf("padding-left")} {style.ValueOf("padding-right")}".Should().Be(expected);

        // The elements, which count apart, are past such a limit too.
        bench.Findings.All.Where(finding => finding.Message.Contains("@page", StringComparison.Ordinal)).Should().HaveCount(findings);
    }

    /// <summary>Names as long as each other are compared to their ends: their length counts.</summary>
    [Theory]
    [InlineData("@page NAME { padding-left: 1px }", "1 @NAME", 102)]
    [InlineData("@page :nth(1 of NAME) { padding-left: 1px }", "1 NAME=1", 104)]
    [InlineData("@page NAME:nth(1) { padding-left: 1px }", "1 @NAME NAME=1", 204)]
    public void Long_names_take_more_steps(string css, string page, int steps)
    {
        var name = new string('n', 6_400);

        Limited(css.Replace("NAME", name, StringComparison.Ordinal), steps).ValueOf("padding-left", Page(page.Replace("NAME", name, StringComparison.Ordinal))).Should().Be("1px");
        Limited(css.Replace("NAME", name, StringComparison.Ordinal), steps - 1).ValueOf("padding-left", Page(page.Replace("NAME", name, StringComparison.Ordinal))).Should().Be("0px");
    }

    /// <summary>Whatever a selector asks for counts, of a page in no group too, and so do the selectors of a rule that is the page's already.</summary>
    [Theory]
    [InlineData(":nth(n)", "", 102)]
    [InlineData(":first", ",", 101)]
    public void Selectors_count_by_all_they_have(string selector, string separator, int steps)
    {
        var css = $"@page {string.Join(separator, Enumerable.Repeat(selector, 100))} {{ padding-left: 1px }}";

        Limited(css, steps).ValueOf("padding-left").Should().Be("1px");
        Limited(css, steps - 1).ValueOf("padding-left").Should().Be("0px");
    }

    [Fact]
    public void All_that_a_rule_declares_counts()
    {
        const string css = "@page { padding-left: 1px !important; @top-left { content: 'a' } }";

        Limited(css, 3).ValueOf("padding-left").Should().Be("1px");
        Limited(css, 2).ValueOf("padding-left").Should().Be("0px");
    }

    /// <summary>The greatest limit is none, though a page takes more steps than that.</summary>
    [Fact]
    public void The_greatest_limit_is_none()
    {
        var bench = Limited("@page { padding-left: 1px } @page :blank:nth(1 of a) { padding-left: 2px }", int.MaxValue);

        bench.ValueOf("padding-left", PageStyleBench.First with { Groups = new CountlessGroups() }).Should().Be("1px");
        bench.Findings.All.Should().BeEmpty();
    }

    private static PageStyleBench Limited(string css, int steps) =>
        new(css, options: PdfRenderOptions.CreateBuilder().Limit(limits => limits.CapSelectorMatchingSteps(steps)).Build());

    /// <summary>Taken once for each selector, what this declares would be four million declarations for one page, and a hundred megabytes.</summary>
    [Fact]
    public void A_rule_is_taken_once_however_many_of_its_selectors_are_the_page_s()
    {
        var declarations = string.Concat(Enumerable.Range(0, 2_000).Select(index => $"--a{index}: 1;"));
        var bench = new PageStyleBench($"@page {string.Join(',', Enumerable.Repeat(":first", 2_000))} {{ {declarations} @top-left {{ content: 'a'; {declarations} }} }}");
        var before = GC.GetAllocatedBytesForCurrentThread();

        bench.Of(PageStyleBench.First).Rules.Should().ContainSingle();
        bench.MarginsOf().Should().ContainSingle();

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(20_000_000);
    }

    /// <summary>The strongest of its selectors that are the page's says how strong it is.</summary>
    [Theory]
    [InlineData("@page :first, :right { padding-left: 2px } @page :right { padding-left: 1px }", "2px")]
    [InlineData("@page :blank:first, :right { padding-left: 1px } @page :right { padding-left: 2px }", "2px")]
    public void A_rule_is_as_strong_as_the_strongest_of_its_selectors_that_are_the_page_s(string css, string expected) =>
        new PageStyleBench(css).ValueOf("padding-left").Should().Be(expected);

    /// <summary>A rule asks nothing of the memory for each page.</summary>
    [Fact]
    public void Asking_rules_of_a_page_allocates_nothing_for_each()
    {
        var page = Page("1 a=1");
        var few = Measure(10);
        var many = Measure(1_000);

        many.Should().BeLessThan(few + 1_000);

        long Measure(int rules)
        {
            var bench = new PageStyleBench(string.Concat(Enumerable.Range(0, rules).Select(index => $"@page :nth({index + 2} of a) {{ padding-left: 1px }}")));
            bench.Of(page);
            var before = GC.GetAllocatedBytesForCurrentThread();
            bench.Of(page);

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }

    /// <summary>Cancels what is being read once something is found in it.</summary>
    private sealed class CancelingReport(CancellationTokenSource source) : ICssReport
    {
        public void Report(PdfDiagnosticSeverity severity, PdfDiagnosticCode code, string message, CssSource sheet, int line, int column) => source.Cancel();
    }

    /// <summary>As many groups as can be counted, none of which is there to be read.</summary>
    private sealed class CountlessGroups : IReadOnlyList<PageGroupPlace>
    {
        public int Count => int.MaxValue;

        public PageGroupPlace this[int index] => throw new NotSupportedException();

        public IEnumerator<PageGroupPlace> GetEnumerator() => throw new NotSupportedException();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class NoContents : IPageMarginContents
    {
        public (double Least, double Most) WidthsOf(in PageMarginStyle box) => default;

        public double HeightOf(in PageMarginStyle box, double width) => 0;
    }
}
