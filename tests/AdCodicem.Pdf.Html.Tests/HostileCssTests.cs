using AdCodicem.Pdf.Html.Resources;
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

        // What is counted is this thread's.
        render.IsCompleted.Should().BeTrue();
        var result = await render;
        result.PageCount.Should().BePositive();
        result.Report.Findings.Select(finding => finding.Code.Value).Distinct().Where(one => !one.StartsWith("css.", StringComparison.Ordinal)).Should().Equal(code is null ? [] : [code], "of {0}", name);
        TestContext.Current.SendDiagnosticMessage($"{name}: {(ThreadCpuTime.Used - used).TotalMilliseconds:F0} ms, {(GC.GetAllocatedBytesForCurrentThread() - allocated) >> 20} MB");
        (ThreadCpuTime.Used - used).Should().BeLessThan(TimeSpan.FromSeconds(10), "of {0}", name);
        (GC.GetAllocatedBytesForCurrentThread() - allocated).Should().BeLessThan(2L << 30, "of {0}", name);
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
