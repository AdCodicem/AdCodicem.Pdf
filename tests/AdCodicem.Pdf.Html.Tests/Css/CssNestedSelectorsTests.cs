using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Tests;

namespace AdCodicem.Pdf.Html.Tests.Css;

/// <summary>What the selectors of a nested rule match and weigh (CSS Nesting 1, sections 3 and 4).</summary>
public class CssNestedSelectorsTests
{
    private const string Document = "<div class=a id=1><p class=b id=2></p><p id=3><span class=a id=4><b class=b id=5></b></span></p></div><p id=6></p><section class='a b' id=7></section>";

    /// <summary>Each answer is Chromium's.</summary>
    [Theory]
    [InlineData("&", "1 4 7")]
    [InlineData("& p", "2 3")]
    [InlineData("p", "2 3")]
    [InlineData("p&", "")]
    [InlineData("&.b", "7")]
    [InlineData(".b&", "7")]
    [InlineData("&&", "1 4 7")]
    [InlineData("> p", "2 3")]
    [InlineData("+ p", "6")]
    [InlineData("~ :is(p)", "6")]
    [InlineData("p + &", "7")]
    [InlineData(":is(&, :foo) p", "2 3")]
    [InlineData(":not(&)", "html head body 2 3 5 6")]
    [InlineData(":has(&)", "html body 1 3")]
    [InlineData(":is(.zz, &:foo, .b)", "2 5 7")]
    [InlineData(".b, & .b", "2 5")]
    [InlineData("& > &", "")]
    [InlineData("> .b &", "")]
    [InlineData("+ p &", "")]
    public void A_nested_selector_is_read_against_the_rule_around_it(string selector, string ids)
    {
        var bed = new SelectorBed(Document);

        bed.Ids(bed.Match(bed.Nest(".a, .a::before", selector)!)).Should().Be(ids);
    }

    [Theory]
    [InlineData("&p")]
    [InlineData("&*")]
    [InlineData("&|p")]
    [InlineData("p >")]
    [InlineData("> > p")]
    [InlineData("> p, :foo")]
    public void One_that_does_not_read_is_dropped(string selector) => new SelectorBed(Document).Nest(".a", selector).Should().BeNull();

    [Theory]
    [InlineData("&", "1")]
    [InlineData("& p", "1 1")]
    [InlineData("&.b", "")]
    public void Out_of_any_rule_it_is_the_root_and_weighs_nothing(string selector, string weighs)
    {
        var bed = new SelectorBed("<p></p>");
        var list = bed.Nest(selector)!;

        bed.Match(list).Should().HaveCount(weighs.Length == 0 ? 0 : 1);
        bed.Selectors[list[0]].Specificity.Should().Be(selector switch { "& p" => CssSpecificity.Type, "&.b" => CssSpecificity.Class, _ => default });
    }

    [Theory]
    [InlineData("p, #a", "&", 1, 0, 0)]
    [InlineData("p, #a", "i", 1, 0, 1)]
    [InlineData("p, #a.b.c::before", "& .x", 0, 1, 1)]
    [InlineData("p::before", "& .x", 0, 1, 0)]
    [InlineData(".a", "&&:is(&)", 0, 3, 0)]
    public void It_weighs_the_most_specific_of_the_elements_around(string around, string selector, int ids, int classes, int types)
    {
        var bed = new SelectorBed("<p>");
        var specificity = bed.Selectors[bed.Nest(around, selector)![0]].Specificity;

        (specificity.Ids, specificity.Classes, specificity.Types).Should().Be((ids, classes, types));
    }

    [Fact]
    public void Its_part_of_an_element_is_kept()
    {
        var bed = new SelectorBed("<p>");

        bed.Selectors[bed.Nest("p", "&::before")![0]].PseudoElement.Should().Be(CssPseudoElement.Before);
        bed.Match(bed.Nest("p", "::before")!).Should().BeEmpty("it is that of what is in the paragraph");
    }

    [Fact]
    public void What_is_nested_in_a_rule_that_does_not_read_is_dropped_and_said_once()
    {
        var bed = new SelectorBed("<p>");
        var selectors = new CssNestedSelectors(bed.Parser);
        var top = bed.Rule("p:unknown");
        var middle = bed.Rule("&", top);

        selectors.TryRead(bed.Rule("&", middle), out _).Should().BeFalse();
        selectors.TryRead(middle, out _).Should().BeFalse();
        selectors.TryRead(top, out _).Should().BeFalse();
        selectors.TryRead(bed.Rule("p"), out _).Should().BeTrue();

        bed.Findings.All.Should().ContainSingle();
    }

    [Fact]
    public void Selectors_are_read_once_for_all_the_rules_made_of_them()
    {
        var bed = new SelectorBed("<p>");
        var selectors = new CssNestedSelectors(bed.Parser);
        var rule = bed.Rule(":host, p");

        selectors.TryRead(rule, out var first).Should().BeTrue();
        selectors.TryRead(bed.Rule("&", rule), out _).Should().BeTrue();
        selectors.TryRead(rule, out var second).Should().BeTrue();

        second.Should().Be(first);
        bed.Findings.All.Should().ContainSingle("what is not supported is said once");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(32)]
    [InlineData(40)]
    public void Rules_nest_as_deep_as_lists_do(int limit)
    {
        var bed = new SelectorBed("<p>", maxDepth: limit);

        bed.Match(bed.Nest([":is(p)", .. Enumerable.Repeat("&", limit - 1)])!).Should().ContainSingle();
        bed.Nest(Enumerable.Repeat("p", limit + 1)).Should().NotBeNull();
        bed.Findings.All.Should().BeEmpty();

        bed.Nest([":is(p)", .. Enumerable.Repeat("&", limit)]).Should().BeNull();
        bed.Nest(["p", .. Enumerable.Repeat("&", limit - 1), ":not(&)"]).Should().BeNull("a list around it is one more");
        bed.Nest(Enumerable.Repeat("p", limit + 2)).Should().BeNull("what is not written counts as well");

        bed.Findings.All.Should().HaveCount(3).And.OnlyContain(finding =>
            finding.Code == PdfDiagnosticCode.LimitSelectorDepth && finding.Severity == PdfDiagnosticSeverity.Warning && finding.Message.Contains("PdfRenderLimits.MaxSelectorDepth "));
    }

    [Fact]
    public void A_rule_around_that_is_too_deep_never_makes_a_selector_match_more()
    {
        var bed = new SelectorBed("<p>", maxDepth: 4);

        bed.Nest(":is(p)", "&", ":is(b, &)").Should().NotBeNull();
        bed.Nest(":is(p)", "&", ":is(b, :is(&))").Should().NotBeNull("b is left");
        bed.Nest(":is(p)", "&", "p:not(b, :is(&))").Should().BeNull("a negation of b alone would match");

        bed.Findings.All.Select(finding => finding.Code).Should().HaveCount(2).And.AllBeEquivalentTo(PdfDiagnosticCode.LimitSelectorDepth);

        bed.Nest(":is(:is(p))", ":is(b, :is(&))", ":not(&)").Should().BeNull("what the rule around lost would match");
    }

    [Fact]
    public void A_limit_lifted_reads_rules_as_deep_as_any_browser_and_takes_no_stack()
    {
        var bed = new SelectorBed("<p>", int.MaxValue, int.MaxValue);
        var rules = Enumerable.Repeat("&", CssSelectorParser.MostNested - 1);
        List<int> found = [];
        var thread = new Thread(
            () =>
            {
                found = bed.Match(bed.Nest([":is(p)", .. rules])!);
                bed.Nest([":is(p)", "&", .. rules]);
            },
            256 * 1024);

        thread.Start();
        thread.Join();

        found.Should().ContainSingle();
        bed.Findings.All.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.CssSelectorUnsupported);
    }

    [Fact]
    public void Rules_within_each_other_without_end_take_no_stack_nor_more_than_their_length()
    {
        var bed = new SelectorBed("<p>");
        var used = ThreadCpuTime.Used;

        bed.Nest(Enumerable.Repeat("&, &", 100_000)).Should().BeNull();

        bed.Findings.All.Should().ContainSingle();
        (ThreadCpuTime.Used - used).Should().BeLessThan(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void Lists_that_double_at_each_level_stop_at_the_guard()
    {
        var bed = new SelectorBed(Document, maxSteps: 100_000);

        bed.Match(bed.Nest([".x", .. Enumerable.Repeat("&, &", 31)])!).Should().BeEmpty();

        bed.Findings.All.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitSelectorCost);
    }

    [Theory]
    [InlineData(".absent", "& i")]
    [InlineData(".absent i", "&")]
    [InlineData(".absent i", "& + i")]
    [InlineData(".absent i", "&:hover, &:first-child")]
    public void What_the_rule_around_cannot_match_is_not_looked_for(string around, string selector)
    {
        var bed = new SelectorBed($"{new StringBuilder().Insert(0, "<div>", 300)}{new StringBuilder().Insert(0, "<i></i>", 1_000)}", maxSteps: 5_000);

        bed.Match(bed.Nest(around, selector)!).Should().BeEmpty();

        bed.Findings.All.Should().BeEmpty();
    }

    [Theory]
    [InlineData("&", 0)]
    [InlineData("&:first-child", 0)]
    [InlineData("b:is(:first-child)", 0)]
    [InlineData("&:is(:first-child)", 0)]
    [InlineData("& > *", 1)]
    public void A_rule_that_asks_what_the_one_around_does_is_tried_where_that_one_is(string selector, int tried)
    {
        var bed = new SelectorBed("<p></p>", maxSteps: 0);
        var index = new CssRuleIndex(bed.Selectors, bed.Tree.IsQuirky);
        bed.Nest("main .x", "&", selector)!.ForEach(nested => index.Add(nested, 1));

        index.Match(bed.Matcher(), bed.Tree.Count - 1, []);

        bed.Findings.All.Should().HaveCount(tried, "trying one is the first step of none allowed");
    }

    [Theory]
    [InlineData(".a.b", 1)]
    [InlineData(".b.a", 0)]
    public void Of_two_names_as_rare_the_first_is_the_one_looked_for(string selector, int tried)
    {
        var bed = new SelectorBed("<p class=a></p>", maxSteps: 0);
        var index = new CssRuleIndex(bed.Selectors, bed.Tree.IsQuirky);
        bed.Nest(selector)!.ForEach(each => index.Add(each, 1));

        index.Match(bed.Matcher(), bed.Tree.Count - 1, []);

        bed.Findings.All.Should().HaveCount(tried);
    }

    [Fact]
    public void A_rule_nested_in_one_of_two_selectors_is_tried_on_the_elements_of_both()
    {
        var bed = new SelectorBed("<i></i><p></p>");
        var index = new CssRuleIndex(bed.Selectors, bed.Tree.IsQuirky);
        bed.Nest("i, p", "&")!.ForEach(selector => index.Add(selector, 1));
        var matches = new List<CssMatch>();

        index.Match(bed.Matcher(), bed.Tree.Count - 1, matches);
        index.Match(bed.Matcher(), bed.Tree.Count - 2, matches);

        matches.Should().HaveCount(2);
    }

    /// <summary>Each answer is Chromium's.</summary>
    [Theory]
    [InlineData("", ".b:has(.c)", ":has(&)")]
    [InlineData("html body 1 2", ":is(.b:has(.c), .c)", ":has(&)")]
    [InlineData("html body 1", ".b:not(:has(.c))", ":has(&)")]
    [InlineData("", ".a:has(.b)", "& .c", ":has(&)")]
    [InlineData("", ".a:has(.b)", ".c:nth-child(1 of & *)", ":has(&)")]
    [InlineData("3", ".a:has(.b)", ".c:nth-child(1 of & *)", ":is(&, :has(&))")]
    [InlineData("3", ".a:has(.b)", ".c:nth-child(1 of & *)", ":is(:has(&), &)")]
    [InlineData("html body 1 2", ".b:has(.c)", ":has(:not(&))")]
    public void A_has_that_comes_within_another_is_true_of_nothing(string ids, params string[] selectors)
    {
        var bed = new SelectorBed("<div id=1 class=a><p id=2 class=b><i id=3 class=c></i></p></div>");

        bed.Ids(bed.Match(bed.Nest(selectors)!)).Should().Be(ids);
    }

    [Fact]
    public void Many_rules_nested_in_a_long_selector_take_no_more_than_their_number()
    {
        var bed = new SelectorBed("<p>");
        var index = new CssRuleIndex(bed.Selectors, bed.Tree.IsQuirky);
        var selectors = new CssNestedSelectors(bed.Parser);
        var rule = bed.Rule(new StringBuilder().Insert(0, ":root", 80_000).ToString());
        selectors.TryRead(bed.Rule("&", rule), out var nested).Should().BeTrue();
        var used = ThreadCpuTime.Used;

        for (var i = 0; i < 120_000; i++)
        {
            index.Add(bed.Selectors.ListAt(nested.Selectors)[0], i);
        }

        (ThreadCpuTime.Used - used).Should().BeLessThan(TimeSpan.FromSeconds(2));
    }

    [Theory]
    [InlineData("&", true)]
    [InlineData("& p:hover", true)]
    [InlineData(" a > b ", true)]
    [InlineData("::before", true)]
    [InlineData("a:is(b, c)", true)]
    [InlineData("s|a", true)]
    [InlineData("", false)]
    [InlineData(" ", false)]
    [InlineData("a, b", false)]
    [InlineData("a >", false)]
    [InlineData("> a", false)]
    [InlineData(":foo", false)]
    [InlineData(":is(a, :foo)", false)]
    [InlineData(":host", false)]
    [InlineData(":is()", false)]
    [InlineData(":where(a,,b)", false)]
    [InlineData("::-webkit-foo", false)]
    [InlineData("::selection", true)]
    [InlineData(":valid", false)]
    [InlineData("::part(a)", false)]
    [InlineData("t|a", false)]
    [InlineData("a || b", false)]
    [InlineData(":is(:is(a))", true)]
    [InlineData(":is(:is(:is(a)))", false)]
    public void A_selector_is_supported_where_every_part_of_it_is(string selector, bool isSupported)
    {
        var namespaces = new CssNamespaces();
        namespaces.Declare("s", 1);
        using var tree = CssParser.ParseStylesheet($"@supports selector({selector}) {{}}", new CssSource("a.css"), new CssFindings());
        var values = tree.ValueOf(tree[0]);
        values.PassWhiteSpace();

        CssSelectorParser.Supports(values.Inside, namespaces, maxDepth: 2).Should().Be(isSupported);
        new DeclaredCssSupport(maxSelectorDepth: 2).SupportsSelector(values.Inside, namespaces).Should().Be(isSupported);
    }
}
