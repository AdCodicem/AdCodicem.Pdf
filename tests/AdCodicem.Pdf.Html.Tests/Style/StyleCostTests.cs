using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Tests;

namespace AdCodicem.Pdf.Html.Tests.Style;

/// <summary>What the style of an element takes of <see cref="PdfRenderLimits.MaxSelectorMatchingSteps"/>, so that nothing it is made from is free.</summary>
public class StyleCostTests
{
    private const string Registered = "@property --r { syntax: '<length>'; inherits: true; initial-value: 1px } ";
    private const string NotInherited = "@property --a { syntax: '*'; inherits: false } @property --b { syntax: '*'; inherits: false } ";

    /// <summary>
    /// What is added to a stylesheet and to a <c>style</c> attribute, and what an element takes more for it, in sixty-fourths of a step, each of sixty-four
    /// elements having a style of its own. A property of its own, for one: 8 for its declaration, 16 to be looked up among those of other styles, 128 to be made,
    /// 32 to be looked for in the two maps there are at least, 16 for its one part, and three steps to be put together. <c>all</c> takes 8 for each longhand there is,
    /// 212 of them. A number that changes otherwise says that a cost did, which the time it takes has to ask for.
    /// </summary>
    [Theory]
    [InlineData("", "height: 1px", 8)]
    [InlineData("", "--a: 1", 392)]
    [InlineData("p { top: 1px }", "", 112)]
    [InlineData("p { top: 1px } p { left: 1px }", "", 224)]
    [InlineData("body p { top: 1px } p { left: 1px }", "", 312)]
    [InlineData("", "text-shadow: 1px 1px, 1px 1px", 208)]
    [InlineData("", "text-shadow: 1em 1px, 1px 1px", 288)]
    [InlineData("body { --b: 1px }", "height: var(--b)", 1488)]
    [InlineData("body { --b: 1px }", "margin: var(--b) var(--b)", 2344)]
    [InlineData("body { --b: 1px }", "--a: var(--b)", 400)]
    [InlineData("", "--a: var(--a)", 200)]
    [InlineData(Registered, "--r: 2px", 1672)]
    [InlineData(NotInherited, "--c: 1", 392)]
    [InlineData(NotInherited + "html { --d: 1; --e: 1; --f: 1 } body { --g: 1 }", "--c: 1", 436)]
    [InlineData("p { height: 1px } p { top: 1px }", "height: revert", 344)]
    [InlineData("p { height: 1px; top: 1px }", "all: revert", 2104)]
    public void What_a_style_is_made_from_is_counted(string css, string style, int cost)
    {
        var without = Taken(string.Empty, string.Empty);

        (Taken(css, style) - without).Should().Be(cost);
    }

    /// <summary>What an element with very many custom properties was given room for is no cost of those after it: emptying as many places takes a quarter of a millisecond each time.</summary>
    [Fact]
    public void An_element_with_very_many_properties_costs_nothing_to_those_after_it()
    {
        var bench = new StyleBench();
        bench.Resolve(string.Concat(Enumerable.Range(0, 1_000_000).Select(index => $"--{index}:1;")));
        bench.Resolve("--a: 1");
        var least = TimeSpan.MaxValue;

        // The fastest of ten, for what else the process does is counted in some.
        for (var turn = 0; turn < 10; turn++)
        {
            var used = ThreadCpuTime.Used;

            for (var index = 0; index < 400; index++)
            {
                bench.Resolve($"--a: {index}");
            }

            used = ThreadCpuTime.Used - used;
            least = used < least ? used : least;
        }

        least.Should().BeLessThan(TimeSpan.FromMilliseconds(40));
    }

    /// <summary>Gives the fewest steps that are enough.</summary>
    private static int Taken(string css, string style)
    {
        var html = $"<!DOCTYPE html><style>{css}</style>{string.Concat(Enumerable.Range(1, 64).Select(index => string.Create(CultureInfo.InvariantCulture, $"<p style='width: {index}px; {style}'></p>")))}";
        var (least, most) = (0, 1 << 20);

        while (most - least > 1)
        {
            var steps = (least + most) / 2;
            var bench = new DocumentBench(html, PdfRenderOptions.Default with { Limits = PdfRenderLimits.Default with { MaxSelectorMatchingSteps = steps } });

            if (bench.Findings.All.Any(one => one.Code == PdfDiagnosticCode.LimitSelectorCost))
            {
                least = steps;
            }
            else
            {
                most = steps;
            }
        }

        return most;
    }
}
