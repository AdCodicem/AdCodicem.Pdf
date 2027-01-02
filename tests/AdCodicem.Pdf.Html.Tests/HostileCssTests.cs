using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Resources;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Tests;

namespace AdCodicem.Pdf.Html.Tests;

/// <summary>Stylesheets made to take the time, the memory or the stack of a render, with the limits as they are by default. They are measured alone: as long as
/// other tests have code compiled beside them, the runtime leaves the loops measured unoptimized, ten times slower and more.</summary>
[Collection(nameof(HostileCssTests))]
[CollectionDefinition(nameof(HostileCssTests), DisableParallelization = true)]
public class HostileCssTests
{
    private const int Many = 100_000;

    /// <summary>A name, the stylesheet, the document, and the code of the guard that is reached, where there is one.</summary>
    public static TheoryData<string, string, string, string?> Stylesheets => new()
    {
        { "rules in rules", Repeat("p{", Many) + "top:0", "<p>", "limit.selector-depth" },
        { "rules in rules that double", Repeat("p,&,&{", 31) + "top:0", Repeat("<p>", 1_000), "limit.selector-cost" },
        { "blocks in blocks", "p{top:" + Repeat("{", Many), "<p>", null },
        { "conditions in conditions", Repeat("@media print{", Many) + "p{top:0}", "<p>", null },
        { "parentheses in a condition", $"@supports {Repeat("(", Many)}top:0{Repeat(")", Many)}{{p{{top:0}}}}", "<p>", null },
        { "layers in layers", Repeat("@layer a{", Many) + "p{top:0}", "<p>", null },
        { "lists in lists", $"{Repeat(":not(", Many)}p{Repeat(")", Many)}{{top:0}}", "<p>", "limit.selector-depth" },
        { "calculations in calculations", $"p{{width:{Repeat("calc(1px + ", Many)}1px{Repeat(")", Many)}}}", "<p>", null },
        { "a million selectors", $"{Repeat("i,", 1_000_000)}p{{top:0}}", "<p>", null },
        { "a million selectors of any element", $"{Repeat("*,", 1_000_000)}p{{top:0}}", Repeat("<p>", 50), "limit.selector-cost" },
        { "places and what follows", Repeat("p:nth-child(odd of :has(~ i)):not(:has(~ b)){top:0}", 1_000), Repeat("<p></p>", 3_000) + "<i></i>", null },
        { "has after has", $"{Repeat("p:has(~ p + p ~ i) ~ ", 20)}p{{top:0}}", Repeat("<p></p>", 3_000), null },
        { "combinators that go back", $"{Repeat("p ~ ", 20)}i ~ p{{top:0}}", Repeat("<p></p>", 3_000), null },
        { "variables that double", $"p{{--v0:1px 1px;{string.Concat(Enumerable.Range(1, 40).Select(index => $"--v{index}:var(--v{index - 1}) var(--v{index - 1});"))}top:var(--v40)}}", "<p>", "limit.custom-property-expansion" },
        { "variables that every element doubles", $"body{{--v:{Repeat("1px ", 30_000)}}}{string.Concat(Enumerable.Range(0, 1_000).Select(index => $"#p{index}{{--w:var(--v) var(--v) {index}px}}"))}", string.Concat(Enumerable.Range(0, 1_000).Select(index => $"<p id=p{index}></p>")), "limit.custom-property-expansion" },
        { "variables in a chain", $"p{{--v0:1px;{string.Concat(Enumerable.Range(1, Many).Select(index => $"--v{index}:var(--v{index - 1});"))}top:var(--v{Many})}}", "<p>", null },
        { "variables in a circle", $"p{{--v0:var(--v{Many});{string.Concat(Enumerable.Range(1, Many).Select(index => $"--v{index}:var(--v{index - 1});"))}top:var(--v1)}}", "<p>", null },
        { "an import of itself", "@import 'again.css';p{top:0}", "<p>", "resource.refused" },
        { "imports that multiply", "@import '1.css';", "<p>", "limit.stylesheet-total-length" },
    };

    [Theory]
    [MemberData(nameof(Stylesheets))]
    public async Task Hostile_stylesheets_end_in_a_render_or_a_guard(string name, string css, string html, string? code)
    {
        using var cost = RenderCost.Start();
        var options = PdfRenderOptions.CreateBuilder().LoadResources(resources => resources.AskResolver(new Sheets())).Build();

        var render = new PdfRenderer(options: options).RenderAsync(HtmlSource.FromText($"<!DOCTYPE html><style>{css}</style>{html}"), Stream.Null, cancellationToken: TestContext.Current.CancellationToken);

        // What is counted is this thread's, and those it starts.
        render.IsCompleted.Should().BeTrue();
        var result = await render;
        result.PageCount.Should().BePositive();
        result.Report.Findings.Select(finding => finding.Code.Value).Distinct().Where(one => !one.StartsWith("css.", StringComparison.Ordinal)).Should().Equal(code is null ? [] : [code], "of {0}", name);
        TestContext.Current.SendDiagnosticMessage($"{name}: {cost.Time.TotalMilliseconds:F0} ms, {cost.Allocated >> 20} MB");
        cost.Time.Should().BeLessThan(TimeSpan.FromSeconds(10), "of {0}", name);
        cost.Allocated.Should().BeLessThan(2L << 30, "of {0}", name);
    }

    /// <summary>A name, what the stylesheet starts with, what it has again until it is as long as all may be together, where <c>#</c> is a number that none of the others has, and what it ends with.</summary>
    public static TheoryData<string, string, string, string> Longest => new()
    {
        { "selectors", "", "b,", "p{top:0}" },
        { "selectors in capitals", "", "B,", "p{top:0}" },
        { "selectors of two compounds", "", "b b,", "p{top:0}" },
        { "selectors of two classes", "", ".a.b,", "p{top:0}" },
        { "selectors of an attribute", "", "[a],", "p{top:0}" },
        { "relative selectors", "", ":has(b),", "p{top:0}" },
        { "rules", "", "b{x:0}", "" },
        { "rules in rules", "", "b{i{s{u{top:0}}}}", "" },
        { "rules in one", "p{", "i{top:0}", "}" },
        { "rules in the one before", "", "p{", "top:0" },
        { "rules of a shorthand", "", "b{font:1px a}", "" },
        { "rules of a custom property of their own", "", "b{--#:0}", "" },
        { "custom properties of one rule", "p{", "--#:0;", "}" },
        { "rules in a layer of their own", "", "@layer n#{b{top:0}}", "" },
        { "rules under a condition", "", "@supports(top:0){b{top:0}}", "" },
        { "rules of pages", "", "@page{margin:0}", "" },
    };

    /// <summary>A stylesheet as long as the limit allows by default takes less than what .NET gives a container of 2 GB, whatever it is made of.</summary>
    [Theory]
    [MemberData(nameof(Longest))]
    public async Task A_stylesheet_as_long_as_all_may_be_takes_a_bounded_memory(string name, string start, string again, string end)
    {
        var limit = (int)PdfRenderLimits.Default.MaxTotalStylesheetLength;
        var css = new StringBuilder("<!DOCTYPE html><style>").Append(start);
        var most = css.Length - start.Length + limit - end.Length;

        for (var index = 0; css.Length + again.Length + 7 < most; index++)
        {
            css.Append(again).Replace("#", index.ToString("x", CultureInfo.InvariantCulture), css.Length - again.Length, again.Length);
        }

        var html = css.Append(end).Append("</style><p>").ToString();
        using var cost = RenderCost.Start();

        var render = new PdfRenderer().RenderAsync(HtmlSource.FromText(html), Stream.Null, cancellationToken: TestContext.Current.CancellationToken);

        render.IsCompleted.Should().BeTrue();
        (await render).Report.Findings.Select(finding => finding.Code.Value).Should().NotContain("limit.stylesheet-total-length", "of {0}", name);
        TestContext.Current.SendDiagnosticMessage($"{name}: {cost.Time.TotalMilliseconds:F0} ms, {cost.Allocated / 1_000_000} MB");
        cost.Allocated.Should().BeLessThan(1_200_000_000, "of {0}", name);
    }

    /// <summary>A name, the stylesheet and the document, where what the rules that match have each element take grows with both.</summary>
    public static TheoryData<string, string, string> Cascades => new()
    {
        { "rules that all match", Repeat("*{color:red}", Many), Own(3_000) },
        { "rules that all match, out of order", Repeat("*{color:red}p{color:red}", Many / 2), Own(3_000) },
        { "rules that go back to the one before", $"@layer{{{Repeat("*{all:revert-layer}", 16_000)}}}", Own(1_000) },
        { "properties that each go back", $"@layer{{{Repeat("*{all:revert-layer}", 16_000)}}}@layer{{*{{{All("revert-layer")}}}}}", Own(1_000) },
        { "layers gone back from, whose numbers a table would keep together", $"@layer{{{Repeat("*{--q:0}", 60_000)}}}{string.Concat(Enumerable.Range(1, 430).Select(index => $"{Repeat("@layer{}", 430)}@layer{{*{{{(index == 430 ? All("revert-layer") : "all:revert-layer")}}}}}"))}", Own(10) },
        // The head stays hidden: with its display, its stylesheet would be five million characters of text to lay out, which is not what is measured.
        { "rules that set every property", Repeat($"*{{{All("inherit")}}}", 1_000) + "head{display:none!important}", Own(5_000) },
        { "custom properties of every element", $"*{{{string.Concat(Enumerable.Range(0, 300).Select(index => $"--v{index}:1;"))}}}", Own(40_000, ";--w:1") },
        { "properties registered that no element inherits", string.Concat(Enumerable.Range(0, 500).Select(index => $"@property --v{index}{{syntax:'*';inherits:false;initial-value:1}}")), string.Concat(Enumerable.Range(0, 40_000).Select(index => $"<p style=--w:{index}>")) },
        { "properties registered and looked for through many levels", string.Concat(Enumerable.Range(0, 510).Select(index => $"@property --r{index}{{syntax:'*';inherits:false;initial-value:1}}")) + "@property --w{syntax:'<length>';inherits:true;initial-value:1px}", string.Concat(Enumerable.Range(0, 12).Select(level => $"<div style='{string.Concat(Enumerable.Range(0, (int)(60_000 * Math.Pow(0.44, level))).Select(index => $"--l{level}n{index}:1;"))}'>")) + string.Concat(Enumerable.Range(0, 20_000).Select(index => $"<p style=--z:{index};--w:1lh>")) },
        { "a value that every element reads again", $"*{{{string.Concat(Enumerable.Range(0, 100).Select(index => $"--v{index}:var(--w);"))}}}", string.Concat(Enumerable.Range(0, 20_000).Select(index => $"<p style=--w:{index}>")) },
        { "a registered syntax that every element reads again", $"{string.Concat(Enumerable.Range(0, 100).Select(index => $"@property --v{index}{{syntax:'<length>';inherits:true;initial-value:1px}}"))}*{{{string.Concat(Enumerable.Range(0, 100).Select(index => $"--v{index}:calc(1em + 2px);"))}}}", Own(20_000, ";--w:1") },
        { "a variable in a circle with many more", $":root{{--b:x}}p{{--a:var(--a) {Repeat("var(--b)", Many)}}}", string.Concat(Enumerable.Range(0, 3_000).Select(index => $"<p style=--z:{index}>")) },
        { "a font given by many variables that wait for it", $"@property --a{{syntax:'<length>';inherits:true;initial-value:1px}}:root{{--b:1}}p{{--a:1em;font-size:{Repeat("var(--b)", Many)}var(--a)}}", Own(3_000) },
        { "a font of each element, with many families", $"*{{font-family:{string.Join(',', Enumerable.Range(0, 64).Select(index => $"{Repeat("a", 250)}{index}"))};width:1ch}}", string.Concat(Enumerable.Range(1, 5_000).Select(index => $"<p style=font-stretch:{index}%>")) },
    };

    /// <summary>With a twenty-fifth of the steps, so that what took minutes is told from what is counted in less than a second.</summary>
    [Theory]
    [MemberData(nameof(Cascades))]
    public async Task What_the_rules_that_match_take_is_counted(string name, string css, string html)
    {
        using var cost = RenderCost.Start();
        var options = PdfRenderOptions.CreateBuilder().Limit(limits => limits.CapSelectorMatchingSteps(2_000_000)).Build();

        var result = await new PdfRenderer(options: options).RenderAsync(HtmlSource.FromText($"<!DOCTYPE html><style>{css}</style>{html}"), Stream.Null, cancellationToken: TestContext.Current.CancellationToken);

        result.Report.Findings.Select(finding => finding.Code.Value).Distinct().Where(one => !one.StartsWith("css.", StringComparison.Ordinal)).Should().Equal(["limit.selector-cost"], "of {0}", name);
        TestContext.Current.SendDiagnosticMessage($"{name}: {cost.Time.TotalMilliseconds:F0} ms");
        cost.Time.Should().BeLessThan(TimeSpan.FromSeconds(5), "of {0}", name);
    }

    /// <summary>A long value or name, and two that are equal, which each element is compared with without their being read.</summary>
    public static TheoryData<string, string, string> LongOnes => new()
    {
        { "families", $"*{{font-family:{Families(500_000)}}}", string.Empty },
        { "an address", $"*{{background-image:url({Repeat("a", 4_000_000)})}}", string.Empty },
        { "a family the units are of", $"*{{font-family:{Repeat("a", 4_000_000)};width:1ch}}", string.Empty },
        { "a family in quotes", $"*{{font-family:'{Repeat("a", 4_000_000)}'}}", string.Empty },
        { "a registered name", $"@property --{Repeat("a", 4_000_000)}{{syntax:'*';inherits:false;initial-value:1}}", string.Concat(Enumerable.Range(0, 20_000).Select(index => $"<p style=--z:{index}>")) },
        { "an inherited name", $":root{{--{Repeat("a", 4_000_000)}:1}}", string.Concat(Enumerable.Range(0, 20_000).Select(index => $"<p style=--z:{index}>")) },
        { "a name that two rules give", $":root{{--{Repeat("a", 3_500_000)}:1}}p{{--{Repeat("a", 3_500_000)}:2}}", string.Concat(Enumerable.Range(0, 20_000).Select(index => $"<p style=--z:{index}>")) },
        { "a name of a variable", $":root{{--{Repeat("a", 3_500_000)}:red}}p{{color:var(--{Repeat("a", 3_500_000)})}}", string.Concat(Enumerable.Range(0, 20_000).Select(index => $"<p style=--z:{index}>")) },
        { "a registered name that an ancestor gives", $"@property --{Repeat("a", 3_500_000)}{{syntax:'*';inherits:false;initial-value:1}}body{{--{Repeat("a", 3_500_000)}:2}}", string.Concat(Enumerable.Range(0, 20_000).Select(index => $"<p style=--z:{index}>")) },
        { "a text that two rules give", $"div{{--x:{Repeat("a", 3_500_000)}}}p{{--x:{Repeat("a", 3_500_000)}}}", $"<div>{string.Concat(Enumerable.Range(0, 20_000).Select(index => $"<p style=--z:{index}>"))}" },
        { "a text that is another to its end", $"div{{--x:b{Repeat("a", 3_500_000)}c}}p{{--x:b{Repeat("a", 3_500_000)}d}}", $"<div>{string.Concat(Enumerable.Range(0, 20_000).Select(index => $"<p style=--z:{index}>"))}" },
        { "texts given without a stylesheet", "p{}", $"<div style='--x:{Repeat("a", 3_500_000)};--b:{Repeat("a", 3_500_000)}'>{string.Concat(Enumerable.Range(0, 20_000).Select(index => $"<p style=--x:var(--b);--z:{index}>"))}" },
        { "equal families among many lists", $"q{{font-family:{Families(500_000)}}}p{{font-family:{Families(500_000)};width:1ch}}", $"<q></q>{string.Concat(Enumerable.Range(0, 4_200).Select(index => $"<u style=font-family:{Repeat("a,", 33)}b{index}></u>"))}" },
        { "equal names of lines beside a length of the font", $"q{{grid-template-rows:[{Repeat("a", 3_500_000)}]1em}}p{{grid-template-rows:[{Repeat("a", 3_500_000)}]1em}}", "<q></q>" },
        { "an element with very many properties", "p{}", $"<div style='{string.Concat(Enumerable.Range(0, 400_000).Select(index => $"--{index}:1;"))}'></div>{string.Concat(Enumerable.Range(0, 40_000).Select(index => $"<p style=--z:{index}>"))}" },
        { "equal families", $"q{{font-family:{Families(500_000)}}}p{{font-family:{Families(500_000)};width:1ch}}", "<q></q>" },
        { "equal addresses", $"q{{background-image:url({Repeat("a", 3_500_000)})}}p{{background-image:url({Repeat("a", 3_500_000)})}}", "<q></q>" },
        { "equal names of lines", $"q{{grid-template-rows:[{Repeat("a ", 1_500_000)}]1px}}p{{grid-template-rows:[{Repeat("a ", 1_500_000)}]1px}}", "<q></q>" },
        { "equal calculations", $".a{{width:{Most(1_000)}}}.b{{width:{Most(1_000)}}}", $"<p class=a>{string.Concat(Enumerable.Range(0, 20_000).Select(index => $"<p class=b style=color:#{index:x6}>"))}" },
        { "a calculation in blocks of other widths", $".b{{width:{Most(1_000)};margin-left:{Most(1_000)};padding-left:{Most(1_000)}}}", string.Concat(Enumerable.Range(0, 20_000).Select(index => $"<div style=width:{index}px><p class=b></div>")) },
        { "lists that differ by the unit of their last one", $"q{{stroke-dasharray:{Repeat("1,", 500_000)}1}}p{{stroke-dasharray:{Repeat("1,", 500_000)}1%}}", "<p></p><q></q>" },
        { "styles that differ by their units", "p{}", string.Concat(Enumerable.Range(0, 40_000).Select(index => $"<p style='margin:{Units(index)};padding:{Units(index >> 4)};inset:{Units(index >> 8)};width:{Units(index >> 12)[..3]};height:{Units(index >> 13)[..3]};min-width:{Units(index >> 14)[..3]};min-height:{Units(index >> 15)[..3]}'>")) },
    };

    [Theory]
    [MemberData(nameof(LongOnes))]
    public async Task A_long_value_costs_an_element_what_a_short_one_does(string name, string css, string before)
    {
        using var cost = RenderCost.Start();

        var result = await new PdfRenderer().RenderAsync(
            HtmlSource.FromText($"<!DOCTYPE html><style>{css}</style>{before}{Own(20_000)}"), Stream.Null, cancellationToken: TestContext.Current.CancellationToken);

        // A list of families has none that is registered.
        result.Report.Findings.Should().OnlyContain(finding => finding.Code == PdfDiagnosticCode.TextFallbackUsed);
        TestContext.Current.SendDiagnosticMessage($"{name}: {cost.Time.TotalMilliseconds:F0} ms");
        cost.Time.Should().BeLessThan(TimeSpan.FromSeconds(8), "of {0}", name);
    }

    /// <summary>Blocks that each take no room, where looking for the best place a page may end at could go through those before, or around, once for each.</summary>
    [Theory]
    [InlineData("<div style=position:absolute;height:0></div>", 1)]
    [InlineData("<div></div>", 500)]
    public async Task Many_blocks_that_take_no_room_are_gone_through_once(string block, int depth)
    {
        using var cost = RenderCost.Start();
        var html = $"<!DOCTYPE html><body>{Repeat("<div>", depth)}<div>start</div>{Repeat(block, 100_000)}{Repeat("</div>", depth)}<p>end";

        var result = await new PdfRenderer().RenderAsync(HtmlSource.FromText(html), Stream.Null, cancellationToken: TestContext.Current.CancellationToken);

        result.PageCount.Should().Be(1);
        TestContext.Current.SendDiagnosticMessage($"{block}: {cost.Time.TotalMilliseconds:F0} ms");
        cost.Time.Should().BeLessThan(TimeSpan.FromSeconds(8));
    }

    /// <summary>Sections that take no room are all on one page, which is laid out again as they are read: twice as many each time.</summary>
    [Fact]
    public async Task Many_sections_on_one_page_are_laid_out_a_few_times()
    {
        using var cost = RenderCost.Start();

        var result = await new PdfRenderer().RenderAsync(HtmlSource.FromSections("<!DOCTYPE html><p>a", Enumerable.Repeat("<div></div>", 10_000)), Stream.Null, cancellationToken: TestContext.Current.CancellationToken);

        result.PageCount.Should().Be(1);
        TestContext.Current.SendDiagnosticMessage($"many sections: {cost.Time.TotalMilliseconds:F0} ms");
        cost.Time.Should().BeLessThan(TimeSpan.FromSeconds(8));
    }

    /// <summary>Fifteen rules for each of a million elements, in proportion: a fiftieth of both the elements and the steps there are by default.</summary>
    [Theory]
    [InlineData("<p class=a>")]
    [InlineData("<p class=a style=margin:{0}px>")]
    public async Task A_million_elements_with_fifteen_rules_each_stay_under_the_limit(string element)
    {
        var html = string.Concat(Enumerable.Range(0, 20_000).Select(index => element.Replace("{0}", index.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)));
        var options = PdfRenderOptions.CreateBuilder().Limit(limits => limits.CapSelectorMatchingSteps(PdfRenderLimits.Default.MaxSelectorMatchingSteps / 50)).Build();

        var result = await new PdfRenderer(options: options).RenderAsync(
            HtmlSource.FromText($"<!DOCTYPE html><style>{Repeat("p{color:red}.a{margin:0}*{width:auto}", 5)}</style>{html}"), Stream.Null, cancellationToken: TestContext.Current.CancellationToken);

        result.Report.Findings.Should().BeEmpty();
    }

    /// <summary>Paragraphs that each have a style like no other's, so that none is shared.</summary>
    private static string Own(int count, string more = "") => string.Concat(Enumerable.Range(0, count).Select(index => string.Create(CultureInfo.InvariantCulture, $"<p style=margin:{index}px{more}>")));

    /// <summary>A calculation that nothing of is worked out before the page is known.</summary>
    private static string Most(int count) => $"max(1px,{string.Join(',', Enumerable.Range(1, count).Select(index => $"{index}%"))})";

    /// <summary>Four lengths of one, in pixels or in hundredths as the bits of a number say.</summary>
    private static string Units(int bits) => string.Join(' ', Enumerable.Range(0, 4).Select(index => (bits >> index & 1) == 0 ? "1px" : "1%"));

    private static string Families(int count) => string.Join(',', Enumerable.Range(0, count).Select(index => $"a{index}"));

    /// <summary>A declaration of each property an element has, with one value.</summary>
    private static string All(string value) => string.Concat(
        Enumerable.Range(0, PropertyTable.LonghandCount).Select(index => PropertyTable.GetLonghand((PropertyId)index)).Where(property => property.Group != StyleGroupId.Sheet).Select(property => $"{property.Name}:{value};"));

    private static string Repeat(string text, int count) => string.Concat(Enumerable.Repeat(text, count));

    /// <summary>A stylesheet that imports itself, and eight that each import the next thirty times.</summary>
    private sealed class Sheets : IHtmlResourceResolver
    {
        public ValueTask<HtmlResourceAnswer> ResolveAsync(HtmlResourceRequest request, CancellationToken cancellationToken)
        {
            var css = request.Address == "again.css" ? "@import 'again.css';" : $"{(request.Address.Value[0] < '8' ? Repeat($"@import '{(char)(request.Address.Value[0] + 1)}.css';", 30) : string.Empty)}p{{top:0}}";

            return new(HtmlResourceContent.FromBytes(System.Text.Encoding.UTF8.GetBytes(css)));
        }
    }
}
