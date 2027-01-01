using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Rendering;
using AdCodicem.Pdf.Html.Resources;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Tests.Css;
using AdCodicem.Pdf.Html.Tests.Style;
using AdCodicem.Pdf.Tests;
using AngleSharp.Html.Parser;

namespace AdCodicem.Pdf.Html.Tests;

/// <summary>Stylesheets made to take the time, the memory or the stack of a render, with the limits as they are by default.</summary>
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
        { "a million selectors of any element", $"{Repeat("*,", 1_000_000)}p{{top:0}}", Repeat("<p>", 50), null },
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
        var used = ThreadCpuTime.Used;
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var options = PdfRenderOptions.CreateBuilder().LoadResources(resources => resources.AskResolver(new Sheets())).Build();

        var render = new PdfRenderer(options: options).RenderAsync(HtmlSource.FromText($"<!DOCTYPE html><style>{css}</style>{html}"), Stream.Null, cancellationToken: TestContext.Current.CancellationToken);
        var codes = CodesOf(css, html, options);

        // What is counted is this thread's.
        render.IsCompleted.Should().BeTrue();
        (await render).PageCount.Should().BePositive();
        (await codes).Where(one => !one.StartsWith("css.", StringComparison.Ordinal)).Should().Equal(code is null ? [] : [code], "of {0}", name);
        TestContext.Current.SendDiagnosticMessage($"{name}: {(ThreadCpuTime.Used - used).TotalMilliseconds:F0} ms, {(GC.GetAllocatedBytesForCurrentThread() - allocated) >> 20} MB");
        (ThreadCpuTime.Used - used).Should().BeLessThan(TimeSpan.FromSeconds(10), "of {0}", name);
        (GC.GetAllocatedBytesForCurrentThread() - allocated).Should().BeLessThan(2L << 30, "of {0}", name);
    }

    /// <summary>Gives the codes of the guards reached where the rules are matched and the styles computed, which a render does not do until the cascade is there.</summary>
    private static async Task<IEnumerable<string>> CodesOf(string css, string html, PdfRenderOptions options)
    {
        var findings = new RenderFindings(options.FindingCapacity);
        var guard = new LimitGuard(options, findings);
        var report = new CssFindings();
        using var rules = new CssRuleSet(new CssLayers());
        using var reader = new StylesheetReader(new ResourceLoader(options.Resources, guard, findings), guard, findings, CssRules.Conditions);
        await reader.ReadAsync(css, new CssSource("document"), ResourceAddress.Root, "utf-8", rules, TestContext.Current.CancellationToken);

        var names = new CssNames();
        var tree = ElementTree.Read(new HtmlParser().ParseDocument($"<!DOCTYPE html>{html}"), names);
        var selectors = new CssSelectors(names);
        var nested = new CssNestedSelectors(new CssSelectorParser(selectors, new CssNamespaces(), options.Limits.MaxSelectorDepth, report));
        var index = new CssRuleIndex(selectors, tree);
        var declared = new List<CascadedDeclaration>[rules.Styles.Count];
        var declarations = new DeclarationReader(report);

        for (var rule = 0; rule < rules.Styles.Count; rule++)
        {
            List<StyleDeclaration> read = [];
            declarations.Read(rules.Styles[rule].Selectors.Tree, rules.Styles[rule].Declarations, read);
            declared[rule] = read.ConvertAll(declaration => new CascadedDeclaration(declaration, new CascadeLevel(CascadeOrigin.Author, 1)));

            if (nested.TryRead(rules.Styles[rule].Selectors, out var list))
            {
                foreach (var selector in selectors.ListAt(list.Selectors))
                {
                    index.Add(selector, rule);
                }
            }
        }

        var matcher = new CssSelectorMatcher(tree, selectors, options.Limits.MaxSelectorMatchingSteps, report);
        var resolver = new StyleResolver(new StyleEnvironment(guard, report), new AssumedFontMeasures(), 800, 1000);
        var styles = new ComputedStyle[tree.Count];
        List<CssMatch> matches = [];

        for (var element = 0; element < tree.Count; element++)
        {
            matches.Clear();
            index.Match(matcher, element, matches);
            var parent = tree[element].Parent;
            styles[element] = resolver.Resolve([.. matches.Select(match => match.Rule).Distinct().Order().SelectMany(rule => declared[rule])], parent < 0 ? null : styles[parent]);
        }

        return findings.ToReport().Findings.Select(finding => finding.Code.Value).Concat(report.All.Select(finding => finding.Code.Value)).Distinct();
    }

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
